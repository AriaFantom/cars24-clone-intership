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
[Route("api/appointments")]
public sealed class AppointmentsController(AppointmentService appointments, UserService users, CarService cars) : ControllerBase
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
        if (await cars.GetByIdAsync(request.CarId, cancellationToken) is null)
            return NotFound(new { message = "Car not found." });

        var appointment = new Appointment
        {
            UserId = request.UserId, CarId = request.CarId, ScheduledAtUtc = request.ScheduledAtUtc,
            Location = request.Location.Trim(), AppointmentType = request.AppointmentType.Trim(),
            Notes = request.Notes.Trim()
        };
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
