using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using backend.Security;
using Microsoft.AspNetCore.Authorization;

namespace backend.Controllers;

[ApiController]
[Authorize]
[Route("api/appointments")]
public sealed class AppointmentsController(AppointmentService appointments, UserService users, CarService cars, MarketplaceStore store) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAppointmentRequest request, CancellationToken cancellationToken)
    {
        request.UserId = User.UserId();
        if (!ObjectId.TryParse(request.CarId, out _)) return BadRequest("Valid carId is required.");
        if (request.ScheduledAtUtc.Kind != DateTimeKind.Utc || request.ScheduledAtUtc <= DateTime.UtcNow)
            return BadRequest("scheduledAtUtc must be a future UTC date.");
        if (await users.GetByIdAsync(request.UserId, cancellationToken) is null)
            return NotFound(new { message = "User not found." });
        var car = await cars.GetByIdAsync(request.CarId, cancellationToken);
        if (car is null)
            return NotFound(new { message = "Car not found." });

        var appointment = new Appointment
        {
            UserId = request.UserId, CarId = request.CarId, ScheduledAtUtc = request.ScheduledAtUtc,
            Location = request.Location.Trim(), AppointmentType = request.AppointmentType.Trim(),
            Notes = request.Notes.Trim()
        };
        if (!string.IsNullOrEmpty(car.SellerId) && car.SellerId != request.UserId)
            appointment.PendingNotices.Add(MarketplaceController.Notice(car.SellerId, "appointment",
                "A buyer requested an appointment", "/dashboard#appointments", "appointment:" + request.CarId));
        await appointments.CreateAsync(appointment, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = appointment.Id }, appointment);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Appointment>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid appointment ID.");
        var appointment = await appointments.GetByIdAsync(id, cancellationToken);
        return appointment is null || appointment.UserId != User.UserId() ? NotFound() : Ok(appointment);
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetByUser(string userId, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(userId, out _)) return BadRequest("Invalid user ID.");
        if (userId != User.UserId()) return NotFound();
        if (await users.GetByIdAsync(userId, cancellationToken) is null) return NotFound();
        var results = new List<object>();
        foreach (var appointment in await appointments.GetByUserIdAsync(userId, cancellationToken))
            results.Add(new { appointment, car = await cars.GetByIdAsync(appointment.CarId, cancellationToken) });
        return Ok(results);
    }

    [HttpGet("seller")]
    public async Task<IActionResult> GetForSeller(CancellationToken ct)
    {
        var ids = (await cars.GetBySellerAsync(User.UserId(), ct)).Select(x => x.Id!).ToArray();
        if (ids.Length == 0) return Ok(Array.Empty<Appointment>());
        return Ok(await store.Appointments.Find(x => ids.Contains(x.CarId))
            .SortByDescending(x => x.CreatedAtUtc).Limit(100).ToListAsync(ct));
    }

    [HttpPost("{id}/{decision}")]
    public async Task<IActionResult> Decide(string id, string decision, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid appointment ID.");
        var status = decision switch { "confirm" => "Confirmed", "decline" => "Declined", "cancel" => "Cancelled", _ => null };
        if (status is null) return NotFound();
        var current = await appointments.GetByIdAsync(id, ct);
        if (current is null) return NotFound();
        var car = await cars.GetByIdAsync(current.CarId, ct);
        var seller = car?.SellerId;
        if (decision == "cancel"
            ? current.UserId != User.UserId()
            : seller != User.UserId() || string.IsNullOrEmpty(seller))
            return NotFound();
        if (decision == "cancel" ? current.Status is not ("Pending" or "Confirmed") : current.Status != "Pending")
            return Conflict(new { message = "This appointment can no longer be changed." });
        var recipient = decision == "cancel" ? seller : current.UserId;
        var update = Builders<Appointment>.Update.Set(x => x.Status, status);
        if (!string.IsNullOrEmpty(recipient) && recipient != User.UserId())
            update = update.Push(x => x.PendingNotices, MarketplaceController.Notice(recipient, "appointment",
                $"An appointment was {status.ToLowerInvariant()}", "/dashboard#appointments", "appointment:" + id));
        var changed = await store.Appointments.FindOneAndUpdateAsync(
            x => x.Id == id && x.Status == current.Status, update,
            new FindOneAndUpdateOptions<Appointment> { ReturnDocument = ReturnDocument.After }, ct);
        return changed is null ? Conflict() : Ok(changed);
    }
}

public sealed class CreateAppointmentRequest
{
    public string UserId { get; set; } = string.Empty;
    [Required] public string CarId { get; set; } = string.Empty;
    [Required] public DateTime ScheduledAtUtc { get; set; }
    [Required, StringLength(200)] public string Location { get; set; } = string.Empty;
    [Required, StringLength(80)] public string AppointmentType { get; set; } = string.Empty;
    [StringLength(2000)] public string Notes { get; set; } = string.Empty;
}
