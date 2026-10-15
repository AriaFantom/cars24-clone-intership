using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace backend.Controllers;

[ApiController, Route("api/pricing")]
public sealed class PricingController(RegionalPricingService pricing) : ControllerBase
{
    [HttpGet("regions")]
    public IActionResult Regions() => Ok(new { version = pricing.RulesVersion, regions = pricing.Regions });

    [HttpGet("context")]
    public IActionResult Context([FromQuery] string? regionId)
    {
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var resolved = pricing.Resolve(regionId, HttpContext.Connection.RemoteIpAddress, null);
        return Ok(new { region = resolved, attribution = "IP location by MaxMind GeoLite2; approximate and user-editable." });
    }

    [Authorize, HttpPost("preview")]
    public async Task<IActionResult> Preview([FromBody] PricingPreviewRequest request, CancellationToken ct)
    {
        if (request.RegionId is not null && !pricing.IsValidRegion(request.RegionId))
            return BadRequest("Invalid region ID.");
        if (!PricingSettingsInput.IsSupportedBodyType(request.BodyType))
            return BadRequest("Unsupported body type.");
        var car = new backend.Models.Car
        {
            Id = "preview", Price = request.BasePrice, Brand = request.Brand.Trim(), Model = request.Model.Trim(),
            Location = request.Location.Trim(), BodyType = request.BodyType.Trim(), IsOffRoad = request.IsOffRoad,
            PricingSettings = request.AutomationEnabled
                ? new() { Enabled = true, MinimumPrice = request.MinimumPrice, MaximumPrice = request.MaximumPrice }
                : new()
        };
        if (request.AutomationEnabled && (request.MinimumPrice is null || request.MaximumPrice is null ||
            request.MinimumPrice < 1 || request.MaximumPrice < request.MinimumPrice))
            return BadRequest("Valid automatic-pricing limits are required.");
        var region = pricing.Resolve(request.RegionId, null, request.Location);
        return Ok(await pricing.EstimateAsync(car, region, ct));
    }
}

public sealed class PricingPreviewRequest
{
    [System.ComponentModel.DataAnnotations.Range(1, 1_000_000_000)] public long BasePrice { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(80)] public string Brand { get; set; } = "";
    [System.ComponentModel.DataAnnotations.StringLength(80)] public string Model { get; set; } = "";
    [System.ComponentModel.DataAnnotations.StringLength(200)] public string Location { get; set; } = "";
    [System.ComponentModel.DataAnnotations.StringLength(30)] public string BodyType { get; set; } = "";
    public bool? IsOffRoad { get; set; }
    public string? RegionId { get; set; }
    public bool AutomationEnabled { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1_000_000_000)] public long? MinimumPrice { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1_000_000_000)] public long? MaximumPrice { get; set; }
}

[ApiController, Route("api/cars")]
public sealed class PricingQuoteController(CarService cars, RegionalPricingService pricing,
    PricingQuoteService quotes) : ControllerBase
{
    [HttpGet("{id}/recommended-price")]
    public async Task<IActionResult> Recommended(string id, [FromQuery] string? regionId, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid car ID.");
        if (regionId is not null && !pricing.IsValidRegion(regionId)) return BadRequest("Invalid region ID.");
        var car = await cars.GetByIdAsync(id, ct);
        if (car is null) return NotFound();
        var region = pricing.Resolve(regionId, HttpContext.Connection.RemoteIpAddress, car.Location);
        return Ok(await pricing.EstimateAsync(car, region, ct));
    }

    [Authorize, HttpPost("{id}/pricing-quote")]
    public async Task<IActionResult> Quote(string id, [FromBody] PricingQuoteRequest request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid car ID.");
        if (!pricing.IsValidRegion(request.RegionId) || !request.RegionConfirmed)
            return BadRequest(new { message = "Confirm a valid pricing region first." });
        var car = await cars.GetByIdAsync(id, ct);
        if (car is null) return NotFound();
        var estimate = await pricing.EstimateAsync(car,
            pricing.Resolve(request.RegionId, null, car.Location), ct);
        var quote = quotes.Create(car, User.UserId(), estimate);
        return Ok(new { token = quote.Token, estimate, expiresAtUtc = quote.ExpiresAtUtc });
    }
}

public sealed class PricingQuoteRequest
{
    public string RegionId { get; set; } = "";
    public bool RegionConfirmed { get; set; }
}
