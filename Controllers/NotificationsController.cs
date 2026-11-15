using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using backend.Models;
using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Controllers;

[ApiController, Authorize, Route("api/notifications")]
public sealed class NotificationsController(MarketplaceStore store, IConfiguration configuration) : ControllerBase
{
    private static readonly string[] Categories = ["appointment", "offer", "priceDrop", "message", "rewards"];

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? before, CancellationToken ct)
    {
        var filter = Builders<NotificationRecord>.Filter.Eq(x => x.UserId, User.UserId()) &
            Builders<NotificationRecord>.Filter.Eq(x => x.InAppEnabled, true);
        if (before is not null)
        {
            if (!ObjectId.TryParse(before, out var cursor)) return BadRequest("Invalid cursor.");
            filter &= Builders<NotificationRecord>.Filter.Lt("_id", cursor);
        }
        var items = await store.Notifications.Find(filter).SortByDescending(x => x.Id).Limit(21).ToListAsync(ct);
        var unread = await store.Notifications.CountDocumentsAsync(
            x => x.UserId == User.UserId() && x.InAppEnabled && x.ReadAtUtc == null, cancellationToken: ct);
        return Ok(new { items = items.Take(20), nextCursor = items.Count > 20 ? items[19].Id : null, unread });
    }

    [HttpPost("{id}/read")]
    public async Task<IActionResult> MarkRead(string id, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid notification ID.");
        var result = await store.Notifications.UpdateOneAsync(
            x => x.Id == id && x.UserId == User.UserId() && x.InAppEnabled && x.ReadAtUtc == null,
            Builders<NotificationRecord>.Update.Set(x => x.ReadAtUtc, DateTime.UtcNow), cancellationToken: ct);
        if (result.MatchedCount > 0) return NoContent();
        return await store.Notifications.Find(x => x.Id == id && x.UserId == User.UserId() && x.InAppEnabled).AnyAsync(ct)
            ? NoContent() : NotFound();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await store.Notifications.UpdateManyAsync(
            x => x.UserId == User.UserId() && x.InAppEnabled && x.ReadAtUtc == null,
            Builders<NotificationRecord>.Update.Set(x => x.ReadAtUtc, DateTime.UtcNow), cancellationToken: ct);
        return NoContent();
    }

    [HttpGet("preferences")]
    public async Task<IActionResult> GetPreferences(CancellationToken ct)
    {
        var stored = await store.Preferences.Find(x => x.UserId == User.UserId()).FirstOrDefaultAsync(ct);
        return Ok(new { preferences = stored ?? new NotificationPreferences { UserId = User.UserId() }, isDefault = stored is null });
    }

    [HttpPost("preferences")]
    public async Task<IActionResult> SetPreferences([FromBody] NotificationPreferencesInput input, CancellationToken ct)
    {
        if (input.InApp is null || input.Push is null ||
            Categories.Any(category => !input.InApp.ContainsKey(category) || !input.Push.ContainsKey(category)) ||
            input.InApp.Keys.Except(Categories).Any() || input.Push.Keys.Except(Categories).Any() ||
            !TimeOnly.TryParseExact(input.QuietStart, "HH:mm", out _) ||
            !TimeOnly.TryParseExact(input.QuietEnd, "HH:mm", out _) ||
            input.QuietStart == input.QuietEnd)
            return BadRequest("Invalid notification preferences.");
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(input.TimeZone); }
        catch (TimeZoneNotFoundException) { return BadRequest("Invalid timezone."); }
        var value = new NotificationPreferences
        {
            UserId = User.UserId(), InApp = input.InApp, Push = input.Push,
            PushPaused = input.PushPaused, QuietHoursEnabled = input.QuietHoursEnabled,
            QuietStart = input.QuietStart, QuietEnd = input.QuietEnd, TimeZone = input.TimeZone
        };
        var previous = await store.Preferences.Find(x => x.UserId == value.UserId).FirstOrDefaultAsync(ct)
            ?? new NotificationPreferences { UserId = value.UserId };
        var changedAt = DateTime.UtcNow;
        value.PushResumedAtUtc = previous.PushPaused && !value.PushPaused
            ? changedAt : previous.PushResumedAtUtc;
        foreach (var category in Categories)
        {
            if (value.InApp[category])
                value.InAppEnabledSince[category] = previous.InApp.GetValueOrDefault(category)
                    ? previous.InAppEnabledSince.GetValueOrDefault(category, DateTime.MinValue) : changedAt;
            if (value.Push[category])
                value.PushEnabledSince[category] = previous.Push.GetValueOrDefault(category)
                    ? previous.PushEnabledSince.GetValueOrDefault(category, DateTime.MinValue) : changedAt;
        }
        await store.Preferences.ReplaceOneAsync(x => x.UserId == value.UserId, value,
            new ReplaceOptions { IsUpsert = true }, ct);
        return Ok(value);
    }

    [HttpGet("push-config")]
    public IActionResult PushConfig()
    {
        var web = configuration.GetSection("Firebase:Web");
        var validOrigin = Uri.TryCreate(configuration["Firebase:FrontendOrigin"], UriKind.Absolute, out var frontend) &&
            (frontend.Scheme == "https" || frontend.Scheme == "http" && frontend.IsLoopback);
        var configured = System.IO.File.Exists(configuration["Firebase:ServiceAccountPath"]) &&
            !string.IsNullOrEmpty(configuration["Firebase:ProjectId"]) &&
            validOrigin &&
            !string.IsNullOrEmpty(web["ApiKey"]) && !string.IsNullOrEmpty(web["AuthDomain"]) &&
            !string.IsNullOrEmpty(web["AppId"]) && !string.IsNullOrEmpty(web["MessagingSenderId"]) &&
            !string.IsNullOrEmpty(web["VapidPublicKey"]);
        return Ok(new {
            mode = configured ? "fcm" : "simulated",
            apiKey = configured ? web["ApiKey"] : null,
            authDomain = configured ? web["AuthDomain"] : null,
            projectId = configured ? configuration["Firebase:ProjectId"] : null,
            appId = configured ? web["AppId"] : null,
            messagingSenderId = configured ? web["MessagingSenderId"] : null,
            vapidPublicKey = configured ? web["VapidPublicKey"] : null
        });
    }

    [HttpPost("devices"), EnableRateLimiting("marketplace")]
    public async Task<IActionResult> RegisterDevice([FromBody] DeviceInput input, CancellationToken ct)
    {
        await store.Devices.ReplaceOneAsync(x => x.InstallationId == input.InstallationId,
            new PushDevice { InstallationId = input.InstallationId, UserId = User.UserId(), LastSeenAtUtc = DateTime.UtcNow },
            new ReplaceOptions { IsUpsert = true }, ct);
        return NoContent();
    }

    [HttpPost("devices/revoke")]
    public async Task<IActionResult> RevokeDevice([FromBody] DeviceInput input, CancellationToken ct)
    {
        await store.Devices.DeleteOneAsync(x => x.InstallationId == input.InstallationId && x.UserId == User.UserId(), ct);
        return NoContent();
    }

    [HttpGet("stream")]
    public async Task Stream(CancellationToken ct)
    {
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers["X-Accel-Buffering"] = "no";
        Response.Headers.CacheControl = "no-store";
        var userId = User.UserId();
        string? last = null;
        while (!ct.IsCancellationRequested)
        {
            var newest = await store.Notifications.Find(x => x.UserId == userId && x.InAppEnabled)
                .SortByDescending(x => x.Id).Limit(1).FirstOrDefaultAsync(ct);
            var newestMessage = await store.Messages.Find(x => x.RecipientId == userId)
                .SortByDescending(x => x.Id).Limit(1).FirstOrDefaultAsync(ct);
            var unreadNotifications = await store.Notifications.CountDocumentsAsync(
                x => x.UserId == userId && x.InAppEnabled && x.ReadAtUtc == null, cancellationToken: ct);
            var unreadMessages = await store.Messages.CountDocumentsAsync(
                x => x.RecipientId == userId && x.ReadAtUtc == null, cancellationToken: ct);
            var signature = newest?.Id + ":" + newestMessage?.Id + ":" + unreadNotifications + ":" + unreadMessages;
            if (signature != last)
            {
                last = signature;
                await Response.WriteAsync($"event: update\ndata: {JsonSerializer.Serialize(new { latest = newest?.Id })}\n\n", ct);
            }
            else await Response.WriteAsync(": heartbeat\n\n", ct);
            await Response.Body.FlushAsync(ct);
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }
}

public sealed class NotificationPreferencesInput
{
    public Dictionary<string, bool>? InApp { get; set; }
    public Dictionary<string, bool>? Push { get; set; }
    public bool PushPaused { get; set; }
    public bool QuietHoursEnabled { get; set; }
    [Required] public string QuietStart { get; set; } = "22:00";
    [Required] public string QuietEnd { get; set; } = "08:00";
    [Required] public string TimeZone { get; set; } = "Asia/Kolkata";
}
public sealed class DeviceInput
{
    [Required, StringLength(512, MinimumLength = 10)] public string InstallationId { get; set; } = "";
}
