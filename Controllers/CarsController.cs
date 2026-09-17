using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace backend.Controllers;

[ApiController]
[Route("api/cars")]
public sealed class CarsController(CarService cars) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Car>>> GetAll(CancellationToken cancellationToken) =>
        Ok(await cars.GetAllAsync(cancellationToken));

    [HttpGet("summaries")]
    public async Task<IActionResult> GetSummaries(CancellationToken cancellationToken)
    {
        var result = (await cars.GetAllAsync(cancellationToken)).Select(car => new
        {
            car.Id, car.Title, car.Brand, car.Model, car.Variant, car.Price, car.Emi,
            car.Location, car.Category, car.Specs.Year, car.Specs.Km, car.Specs.Fuel,
            car.Specs.Transmission, car.Specs.Owner,
            Image = car.Images.FirstOrDefault()
        });
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Car>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid car ID.");
        var car = await cars.GetByIdAsync(id, cancellationToken);
        return car is null ? NotFound() : Ok(car);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCarRequest request, CancellationToken cancellationToken)
    {
        var car = new Car
        {
            Title = request.Title.Trim(), Brand = request.Brand.Trim(), Model = request.Model.Trim(),
            Variant = request.Variant.Trim(), Price = request.Price, Emi = request.Emi,
            Location = request.Location.Trim(), Category = request.Category.Trim(),
            Specs = request.Specs, Images = request.Images, Features = request.Features,
            Highlights = request.Highlights
        };
        await cars.CreateAsync(car, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = car.Id }, car);
    }
}

public sealed class CreateCarRequest
{
    [Required] public string Title { get; set; } = string.Empty;
    [Required] public string Brand { get; set; } = string.Empty;
    [Required] public string Model { get; set; } = string.Empty;
    public string Variant { get; set; } = string.Empty;
    [Range(0, long.MaxValue)] public long Price { get; set; }
    [Range(0, long.MaxValue)] public long? Emi { get; set; }
    [Required] public string Location { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    [Required] public CarSpecs Specs { get; set; } = new();
    public List<string> Images { get; set; } = [];
    public List<string> Features { get; set; } = [];
    public List<string> Highlights { get; set; } = [];
}
