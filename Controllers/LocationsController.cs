using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController, Route("api/locations")]
public sealed class LocationsController(LocationService locations) : ControllerBase
{
    [HttpGet("cities")]
    public IActionResult Cities([FromQuery] string? query)
    {
        var cities = locations.Cities.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(query))
        {
            if (query.Length > 80) return BadRequest(new { message = "City search is too long." });
            cities = cities.Where(city => city.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                city.State.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                city.Aliases.Any(alias => alias.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }
        return Ok(new { version = locations.Version, cities = cities.Take(20) });
    }

    [HttpPost("resolve"), EnableRateLimiting("location-resolution")]
    public IActionResult Resolve([FromBody] ResolveCityRequest request) =>
        Ok(locations.Resolve(request.Latitude, request.Longitude, request.AccuracyMeters));

    [HttpGet("facilities")]
    public IActionResult Facilities([FromQuery] string cityId)
    {
        var city = locations.Find(cityId);
        return city is null ? BadRequest(new { message = "Choose a supported city." }) :
            Ok(new { city = city.Id, facilities = locations.Facilities(city.Id), attribution = "© OpenStreetMap contributors", catalogVersion = locations.Version });
    }
}
