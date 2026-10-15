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
    RegionalPricingService pricing, ILogger<CarsController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Car>>> GetAll([FromQuery] string? regionId, CancellationToken cancellationToken)
    {
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var result = await cars.GetAllAsync(cancellationToken);
        foreach (var car in result) await AddEnrichment(car, regionId, cancellationToken);
        return Ok(result);
    }

    [HttpGet("summaries")]
    public async Task<IActionResult> GetSummaries([FromQuery] string? regionId, CancellationToken cancellationToken)
    {
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var all = await cars.GetAllAsync(cancellationToken);
        foreach (var car in all) await AddEnrichment(car, regionId, cancellationToken);
        var result = all.Select(car => new
        {
            car.Id, car.Title, car.Brand, car.Model, car.Variant, car.Price, car.Emi,
            car.Location, car.Category, car.Specs.Year, car.Specs.Km, car.Specs.Fuel,
            car.Specs.Transmission, car.Specs.Owner,
            Image = car.Images.FirstOrDefault(),
            car.Maintenance, car.Pricing
        });
        return Ok(result);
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
            Location = request.Location.Trim(), Category = "Direct seller",
            BodyType = request.BodyType.Trim(), IsOffRoad = request.IsOffRoad,
            PricingSettings = CreatePricingSettings(request.Price, request.PricingSettings),
            Specs = request.Specs, Images = request.Images, Features = request.Features,
            Highlights = request.Highlights
        };
        await cars.CreateAsync(car, cancellationToken);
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
}

public sealed class CreateCarRequest
{
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Brand { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Model { get; set; } = string.Empty;
    [StringLength(100)] public string Variant { get; set; } = string.Empty;
    [Range(1, 1000000000)] public long Price { get; set; }
    [Range(0, long.MaxValue)] public long? Emi { get; set; }
    [Required, StringLength(200)] public string Location { get; set; } = string.Empty;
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
