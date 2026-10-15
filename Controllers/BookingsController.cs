using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using backend.Security;
using Microsoft.AspNetCore.Authorization;

namespace backend.Controllers;

[ApiController]
[Authorize]
[Route("api/bookings")]
public sealed class BookingsController(BookingService bookings, UserService users, CarService cars,
    PricingQuoteService quotes) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateBookingRequest request, CancellationToken cancellationToken)
    {
        request.UserId = User.UserId();
        if (!ObjectId.TryParse(request.CarId, out _)) return BadRequest("Valid carId is required.");
        if (request.PreferredAtUtc.Kind != DateTimeKind.Utc || request.PreferredAtUtc <= DateTime.UtcNow)
            return BadRequest("preferredAtUtc must be a future UTC date.");
        if (await users.GetByIdAsync(request.UserId, cancellationToken) is null)
            return NotFound(new { message = "User not found." });
        var car = await cars.GetByIdAsync(request.CarId, cancellationToken);
        if (car is null)
            return NotFound(new { message = "Car not found." });
        PricingQuotePayload quote;
        try { quote = quotes.Validate(request.QuoteToken, car, User.UserId()); }
        catch (InvalidOperationException error) { return Conflict(new { message = error.Message }); }

        var booking = new Booking
        {
            UserId = request.UserId, CarId = request.CarId, Name = request.Name.Trim(),
            Phone = request.Phone.Trim(), Email = request.Email.Trim(), Address = request.Address.Trim(),
            PreferredAtUtc = request.PreferredAtUtc, PaymentMethod = request.PaymentMethod.Trim(),
            LoanRequired = request.LoanRequired, DownPayment = request.DownPayment,
            QuotedAskingPrice = quote.EffectivePrice, PricingRegionId = quote.RegionId,
            QuoteExpiresAtUtc = quote.ExpiresAtUtc
        };
        await bookings.CreateAsync(booking, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = booking.Id }, booking);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Booking>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid booking ID.");
        var booking = await bookings.GetByIdAsync(id, cancellationToken);
        return booking is null || booking.UserId != User.UserId() ? NotFound() : Ok(booking);
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetByUser(string userId, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(userId, out _)) return BadRequest("Invalid user ID.");
        if (userId != User.UserId()) return NotFound();
        if (await users.GetByIdAsync(userId, cancellationToken) is null) return NotFound();
        var results = new List<object>();
        foreach (var booking in await bookings.GetByUserIdAsync(userId, cancellationToken))
            results.Add(new { booking, car = await cars.GetByIdAsync(booking.CarId, cancellationToken) });
        return Ok(results);
    }
}

public sealed class CreateBookingRequest
{
    public string UserId { get; set; } = string.Empty;
    [Required] public string CarId { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Name { get; set; } = string.Empty;
    [Required, Phone, StringLength(30)] public string Phone { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(500)] public string Address { get; set; } = string.Empty;
    [Required] public DateTime PreferredAtUtc { get; set; }
    [Required, StringLength(80)] public string PaymentMethod { get; set; } = string.Empty;
    public bool LoanRequired { get; set; }
    [Range(0, long.MaxValue)] public long? DownPayment { get; set; }
    [Required] public string QuoteToken { get; set; } = string.Empty;
}
