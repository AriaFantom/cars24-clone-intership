using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Controllers;

[ApiController, Authorize, Route("api/conversations")]
public sealed class ConversationsController(MarketplaceStore store, UserService users) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var conversations = await store.Conversations.Find(x => x.BuyerId == User.UserId() || x.SellerId == User.UserId())
            .SortByDescending(x => x.CreatedAtUtc).Limit(100).ToListAsync(ct);
        var result = new List<object>();
        foreach (var conversation in conversations)
        {
            var unread = await store.Messages.CountDocumentsAsync(
                x => x.ConversationId == conversation.Id && x.RecipientId == User.UserId() && x.ReadAtUtc == null,
                cancellationToken: ct);
            result.Add(new { conversation, unread });
        }
        return Ok(result);
    }

    [HttpPost, EnableRateLimiting("marketplace")]
    public async Task<IActionResult> Open([FromBody] OpenConversationInput input, CancellationToken ct)
    {
        if (!ObjectId.TryParse(input.CarId, out _)) return BadRequest("Invalid car ID.");
        var car = await store.Cars.Find(x => x.Id == input.CarId).FirstOrDefaultAsync(ct);
        if (car is null || string.IsNullOrEmpty(car.SellerId) || car.SellerId == User.UserId() ||
            await users.GetByIdAsync(car.SellerId, ct) is null)
            return BadRequest(new { message = "Messaging is unavailable for this listing." });
        var existing = await store.Conversations.Find(x => x.CarId == input.CarId && x.BuyerId == User.UserId()).FirstOrDefaultAsync(ct);
        if (existing is not null) return Ok(existing);
        var conversation = new Conversation { CarId = input.CarId, BuyerId = User.UserId(), SellerId = car.SellerId };
        try { await store.Conversations.InsertOneAsync(conversation, cancellationToken: ct); return Ok(conversation); }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return Ok(await store.Conversations.Find(x => x.CarId == input.CarId && x.BuyerId == User.UserId()).FirstAsync(ct));
        }
    }

    [HttpGet("{id}/messages")]
    public async Task<IActionResult> Messages(string id, [FromQuery] string? before, CancellationToken ct)
    {
        var conversation = await OwnConversation(id, ct);
        if (conversation is null) return NotFound();
        var filter = Builders<ChatMessage>.Filter.Eq(x => x.ConversationId, id);
        if (before is not null)
        {
            if (!ObjectId.TryParse(before, out var cursor)) return BadRequest("Invalid cursor.");
            filter &= Builders<ChatMessage>.Filter.Lt("_id", cursor);
        }
        var items = await store.Messages.Find(filter).SortByDescending(x => x.Id).Limit(21).ToListAsync(ct);
        return Ok(new { items = items.Take(20), nextCursor = items.Count > 20 ? items[19].Id : null });
    }

    [HttpPost("{id}/messages"), EnableRateLimiting("marketplace")]
    public async Task<IActionResult> Send(string id, [FromBody] SendMessageInput input, CancellationToken ct)
    {
        var conversation = await OwnConversation(id, ct);
        if (conversation is null) return NotFound();
        if (conversation.BlockedBy is not null) return Conflict(new { message = "This conversation is blocked." });
        if (!Guid.TryParse(input.ClientMessageId, out var clientId)) return BadRequest("Invalid message ID.");
        if (string.IsNullOrWhiteSpace(input.Text)) return BadRequest("Enter a message.");
        var recipient = conversation.BuyerId == User.UserId() ? conversation.SellerId : conversation.BuyerId;
        var message = new ChatMessage
        {
            ConversationId = id, ClientMessageId = clientId.ToString("N"), SenderId = User.UserId(),
            RecipientId = recipient, Text = input.Text.Trim(),
            PendingNotices = [MarketplaceController.Notice(recipient, "message", "You have a new message",
                "/dashboard?conversation=" + id + "#messages", "conversation:" + id)]
        };
        try { await store.Messages.InsertOneAsync(message, cancellationToken: ct); return Ok(message); }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            var original = await store.Messages.Find(x => x.ConversationId == id && x.ClientMessageId == clientId.ToString("N") &&
                x.SenderId == User.UserId()).FirstOrDefaultAsync(ct);
            return original is null ? Conflict() : Ok(original);
        }
    }

    [HttpPost("{id}/read")]
    public async Task<IActionResult> Read(string id, CancellationToken ct)
    {
        if (await OwnConversation(id, ct) is null) return NotFound();
        await store.Messages.UpdateManyAsync(
            x => x.ConversationId == id && x.RecipientId == User.UserId() && x.ReadAtUtc == null,
            Builders<ChatMessage>.Update.Set(x => x.ReadAtUtc, DateTime.UtcNow), cancellationToken: ct);
        await store.Notifications.UpdateManyAsync(
            x => x.UserId == User.UserId() && x.Category == "message" &&
                x.EntityKey == "conversation:" + id && x.ReadAtUtc == null,
            Builders<NotificationRecord>.Update.Set(x => x.ReadAtUtc, DateTime.UtcNow), cancellationToken: ct);
        return NoContent();
    }

    [HttpPost("{id}/{decision}")]
    public async Task<IActionResult> Block(string id, string decision, CancellationToken ct)
    {
        var conversation = await OwnConversation(id, ct);
        if (conversation is null) return NotFound();
        if (decision is not ("block" or "unblock")) return NotFound();
        var filter = Builders<Conversation>.Filter.Eq(x => x.Id, id) &
            Builders<Conversation>.Filter.Eq(x => x.BlockedBy, decision == "block" ? null : User.UserId());
        var changed = await store.Conversations.FindOneAndUpdateAsync(filter,
            Builders<Conversation>.Update.Set(x => x.BlockedBy, decision == "block" ? User.UserId() : null),
            new FindOneAndUpdateOptions<Conversation> { ReturnDocument = ReturnDocument.After }, ct);
        return changed is null ? Conflict() : Ok(changed);
    }

    private async Task<Conversation?> OwnConversation(string id, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return null;
        return await store.Conversations.Find(x => x.Id == id &&
            (x.BuyerId == User.UserId() || x.SellerId == User.UserId())).FirstOrDefaultAsync(ct);
    }
}

public sealed class OpenConversationInput { [Required] public string CarId { get; set; } = ""; }
public sealed class SendMessageInput
{
    [Required] public string ClientMessageId { get; set; } = "";
    [StringLength(2000)] public string Text { get; set; } = "";
}
