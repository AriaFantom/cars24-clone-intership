using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;

namespace backend.Controllers;

[ApiController]
[Route("api/bookings")]
public sealed class BookingsController(BookingService bookings, UserService users, CarService cars) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateBookingRequest request, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(request.UserId, out _) || !ObjectId.TryParse(request.CarId, out _))
            return BadRequest("Valid userId and carId are required.");
        if (request.PreferredAtUtc == default)
            return BadRequest("preferredAtUtc is required.");
        if (await users.GetByIdAsync(request.UserId, cancellationToken) is null)
            return NotFound(new { message = "User not found." });
        if (await cars.GetByIdAsync(request.CarId, cancellationToken) is null)
            return NotFound(new { message = "Car not found." });

        var booking = new Booking
        {
            UserId = request.UserId, CarId = request.CarId, Name = request.Name.Trim(),
            Phone = request.Phone.Trim(), Email = request.Email.Trim(), Address = request.Address.Trim(),
            PreferredAtUtc = request.PreferredAtUtc, PaymentMethod = request.PaymentMethod.Trim(),
            LoanRequired = request.LoanRequired, DownPayment = request.DownPayment
        };
        await bookings.CreateAsync(booking, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = booking.Id }, booking);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Booking>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid booking ID.");
        var booking = await bookings.GetByIdAsync(id, cancellationToken);
        return booking is null ? NotFound() : Ok(booking);
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetByUser(string userId, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(userId, out _)) return BadRequest("Invalid user ID.");
        if (await users.GetByIdAsync(userId, cancellationToken) is null) return NotFound();
        var results = new List<object>();
        foreach (var booking in await bookings.GetByUserIdAsync(userId, cancellationToken))
            results.Add(new { booking, car = await cars.GetByIdAsync(booking.CarId, cancellationToken) });
        return Ok(results);
    }
}

public sealed class CreateBookingRequest
{
    [Required] public string UserId { get; set; } = string.Empty;
    [Required] public string CarId { get; set; } = string.Empty;
    [Required] public string Name { get; set; } = string.Empty;
    [Required, Phone] public string Phone { get; set; } = string.Empty;
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required] public string Address { get; set; } = string.Empty;
    [Required] public DateTime PreferredAtUtc { get; set; }
    [Required] public string PaymentMethod { get; set; } = string.Empty;
    public bool LoanRequired { get; set; }
    [Range(0, long.MaxValue)] public long? DownPayment { get; set; }
}
