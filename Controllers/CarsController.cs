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
public sealed class CarsController(CarService cars, MaintenanceEstimateService maintenance, ILogger<CarsController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Car>>> GetAll(CancellationToken cancellationToken)
    {
        var result = await cars.GetAllAsync(cancellationToken);
        foreach (var car in result) AddMaintenance(car);
        return Ok(result);
    }

    [HttpGet("summaries")]
    public async Task<IActionResult> GetSummaries(CancellationToken cancellationToken)
    {
        var all = await cars.GetAllAsync(cancellationToken);
        foreach (var car in all) AddMaintenance(car);
        var result = all.Select(car => new
        {
            car.Id, car.Title, car.Brand, car.Model, car.Variant, car.Price, car.Emi,
            car.Location, car.Category, car.Specs.Year, car.Specs.Km, car.Specs.Fuel,
            car.Specs.Transmission, car.Specs.Owner,
            Image = car.Images.FirstOrDefault(),
            car.Maintenance
        });
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Car>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid car ID.");
        var car = await cars.GetByIdAsync(id, cancellationToken);
        if (car is null) return NotFound();
        AddMaintenance(car);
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
        var car = new Car
        {
            SellerId = User.UserId(),
            Title = request.Title.Trim(), Brand = request.Brand.Trim(), Model = request.Model.Trim(),
            Variant = request.Variant.Trim(), Price = request.Price, Emi = request.Emi,
            Location = request.Location.Trim(), Category = "Direct seller",
            Specs = request.Specs, Images = request.Images, Features = request.Features,
            Highlights = request.Highlights
        };
        await cars.CreateAsync(car, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = car.Id }, car);
    }

    [HttpGet("mine")]
    [Authorize]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken) =>
        Ok(await cars.GetBySellerAsync(User.UserId(), cancellationToken));

    private void AddMaintenance(Car car)
    {
        try { car.Maintenance = maintenance.Estimate(car).Summary; }
        catch (Exception exception)
        {
            logger.LogError(exception, "Maintenance summary failed for car {CarId}", car.Id);
        }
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
    [Required] public CarSpecs Specs { get; set; } = new();
    [MaxLength(30)] public List<string> Images { get; set; } = [];
    [MaxLength(30)] public List<string> Features { get; set; } = [];
    [MaxLength(30)] public List<string> Highlights { get; set; } = [];
}
