using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using backend.Security;
using Microsoft.AspNetCore.Authorization;

namespace backend.Controllers;

[ApiController]
[Route("api/cars")]
public sealed class CarsController(CarService cars, MaintenanceEstimateService maintenance,
    RegionalPricingService pricing, CarSearchService search, TimeProvider clock,
    LocationService locations, ILogger<CarsController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Car>>> GetAll([FromQuery] string? regionId, [FromQuery] string? cityId, CancellationToken cancellationToken)
    {
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var result = await cars.GetAllAsync(cancellationToken);
        if (cityId is not null)
        {
            if (locations.Find(cityId) is null) return BadRequest("Invalid city ID.");
            result = result.Where(x => string.Equals(x.CityId, cityId, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        foreach (var car in result) await AddEnrichment(car, regionId, cancellationToken);
        return Ok(result);
    }

    [HttpGet("summaries")]
    public async Task<IActionResult> GetSummaries([FromQuery] string? regionId, [FromQuery] string? cityId, CancellationToken cancellationToken)
    {
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var all = await cars.GetAllAsync(cancellationToken);
        if (cityId is not null)
        {
            if (locations.Find(cityId) is null) return BadRequest("Invalid city ID.");
            all = all.Where(x => string.Equals(x.CityId, cityId, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        foreach (var car in all) await AddEnrichment(car, regionId, cancellationToken);
        var result = all.Select(car => new
        {
            car.Id, car.Title, car.Brand, car.Model, car.Variant, car.Price, car.Emi,
            car.Location, car.CityId, car.Category, car.Specs.Year, car.Specs.Km, car.Specs.Fuel,
            car.Specs.Transmission, car.Specs.Owner,
            Image = car.Images.FirstOrDefault(),
            car.Maintenance, car.Pricing
        });
        return Ok(result);
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] CarSearchRequest request, CancellationToken cancellationToken)
    {
        var city = locations.Find(request.CityId);
        if (city is null) return BadRequest(new { message = "Choose a supported city before searching." });
        if (request.RegionId is not null && !request.RegionId.Equals(city.PricingRegionId, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "The pricing region must match the selected discovery city." });
        request.CityId = city.Id;
        request.RegionId = city.PricingRegionId;
        if (request.RegionId is not null && !pricing.IsValidRegion(request.RegionId))
            return BadRequest(new { message = "Invalid region ID." });
        if (request.Query?.Length > 120)
            return BadRequest(new { message = "Search must be 120 characters or fewer." });
        var selections = new[] { request.Brand, request.Model, request.Fuel, request.Transmission,
            request.BodyType, request.Owner, request.Location, request.Category };
        if (selections.Any(group => group.Count > 50 || group.Any(value => value.Length > 100)))
            return BadRequest(new { message = "Too many filter values or a filter value is too long." });
        if (!new[] { "relevance", "newest", "price-asc", "price-desc" }.Contains(request.Sort, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Unsupported sort value." });
        request.Sort = request.Sort.ToLowerInvariant();
        if (InvalidRange(request.MinPrice, request.MaxPrice) || InvalidRange(request.MinYear, request.MaxYear) ||
            InvalidRange(request.MinKm, request.MaxKm))
            return BadRequest(new { message = "A minimum filter value cannot exceed its maximum." });
        try
        {
            return Ok(await search.SearchAsync(request, HttpContext.Connection.RemoteIpAddress, cancellationToken));
        }
        catch (CarSearchValidationException error) { return BadRequest(new { message = error.Message }); }
        catch (SearchSnapshotUnavailableException error)
        {
            logger.LogWarning(error, "Search request failed because the initial snapshot is unavailable");
            return Problem(error.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("suggestions")]
    public async Task<IActionResult> Suggestions([FromQuery, StringLength(120)] string query,
        [FromQuery] string? cityId, CancellationToken cancellationToken)
    {
        var city = locations.Find(cityId);
        if (city is null) return BadRequest(new { message = "Choose a supported city before searching." });
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
            return Ok(new CarSuggestionsResponse([], DateTime.UtcNow));
        try { return Ok(await search.SuggestionsAsync(query, city.Id, cancellationToken)); }
        catch (CarSearchValidationException error) { return BadRequest(new { message = error.Message }); }
        catch (SearchSnapshotUnavailableException error)
        {
            logger.LogWarning(error, "Suggestion request failed because the initial snapshot is unavailable");
            return Problem(error.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Car>> GetById(string id, [FromQuery] string? regionId, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid car ID.");
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var car = await cars.GetByIdAsync(id, cancellationToken);
        if (car is null) return NotFound();
        await AddEnrichment(car, regionId, cancellationToken);
        return Ok(car);
    }

    [HttpGet("{id}/maintenance-estimate")]
    public async Task<IActionResult> GetMaintenanceEstimate(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid car ID.");
        var car = await cars.GetByIdAsync(id, cancellationToken);
        if (car is null) return NotFound();
        try { return Ok(maintenance.Estimate(car)); }
        catch (Exception exception)
        {
            logger.LogError(exception, "Maintenance estimate failed for car {CarId}", id);
            return Problem("Maintenance estimate is temporarily unavailable.", statusCode: 503);
        }
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] CreateCarRequest request, CancellationToken cancellationToken)
    {
        var city = locations.Find(request.CityId);
        if (city is null) return BadRequest("Choose a supported listing city.");
        if (!PricingSettingsInput.IsSupportedBodyType(request.BodyType))
            return BadRequest("Unsupported body type.");
        if (request.PricingSettings?.Enabled == true &&
            (request.PricingSettings.MinimumPrice is not { } minimum ||
             request.PricingSettings.MaximumPrice is not { } maximum || minimum < 1 || maximum < minimum))
            return BadRequest("Valid automatic-pricing limits are required.");
        var car = new Car
        {
            SellerId = User.UserId(),
            Title = request.Title.Trim(), Brand = request.Brand.Trim(), Model = request.Model.Trim(),
            Variant = request.Variant.Trim(), Price = request.Price, Emi = request.Emi,
            Location = city.Name, CityId = city.Id, Category = "Direct seller",
            BodyType = request.BodyType.Trim(), IsOffRoad = request.IsOffRoad,
            PricingSettings = CreatePricingSettings(request.Price, request.PricingSettings),
            Specs = request.Specs, Images = request.Images, Features = request.Features,
            Highlights = request.Highlights, PublishedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        await cars.CreateAsync(car, cancellationToken);
        search.Invalidate();
        return CreatedAtAction(nameof(GetById), new { id = car.Id }, car);
    }

    [HttpGet("mine")]
    [Authorize]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        var result = await cars.GetBySellerAsync(User.UserId(), cancellationToken);
        foreach (var car in result) await AddEnrichment(car, null, cancellationToken);
        return Ok(result);
    }

    private async Task AddEnrichment(Car car, string? regionId, CancellationToken ct)
    {
        try { car.Maintenance = maintenance.Estimate(car).Summary; }
        catch (Exception exception)
        {
            logger.LogError(exception, "Maintenance summary failed for car {CarId}", car.Id);
        }
        try
        {
            var region = pricing.Resolve(regionId, HttpContext.Connection.RemoteIpAddress, car.Location);
            car.Pricing = await pricing.EstimateAsync(car, region, ct);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Regional price estimate failed for car {CarId}", car.Id);
        }
    }

    private static AutomaticPricingSettings CreatePricingSettings(long basePrice, PricingSettingsInput? input)
    {
        if (input is null || !input.Enabled) return new();
        return new() { Enabled = true, MinimumPrice = input.MinimumPrice, MaximumPrice = input.MaximumPrice };
    }

    private static bool InvalidRange<T>(T? minimum, T? maximum) where T : struct, IComparable<T> =>
        minimum.HasValue && maximum.HasValue && minimum.Value.CompareTo(maximum.Value) > 0;
}

public sealed class CreateCarRequest
{
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Brand { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Model { get; set; } = string.Empty;
    [StringLength(100)] public string Variant { get; set; } = string.Empty;
    [Range(1, 1000000000)] public long Price { get; set; }
    [Range(0, long.MaxValue)] public long? Emi { get; set; }
    [StringLength(200)] public string Location { get; set; } = string.Empty;
    [Required, StringLength(80)] public string CityId { get; set; } = string.Empty;
    [StringLength(50)] public string Category { get; set; } = string.Empty;
    [StringLength(30)] public string BodyType { get; set; } = string.Empty;
    public bool? IsOffRoad { get; set; }
    public PricingSettingsInput? PricingSettings { get; set; }
    [Required] public CarSpecs Specs { get; set; } = new();
    [MaxLength(30)] public List<string> Images { get; set; } = [];
    [MaxLength(30)] public List<string> Features { get; set; } = [];
    [MaxLength(30)] public List<string> Highlights { get; set; } = [];
}

public sealed class PricingSettingsInput
{
    private static readonly HashSet<string> SupportedBodyTypes = new(StringComparer.OrdinalIgnoreCase)
        { "", "Hatchback", "Sedan", "SUV", "MUV", "Coupe", "Other" };
    public bool Enabled { get; set; }
    [Range(1, 1_000_000_000)] public long? MinimumPrice { get; set; }
    [Range(1, 1_000_000_000)] public long? MaximumPrice { get; set; }
    [StringLength(30)] public string? BodyType { get; set; }
    public bool? IsOffRoad { get; set; }

    public static bool IsSupportedBodyType(string? value) =>
        value is null || SupportedBodyTypes.Contains(value.Trim());
}
