using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;

namespace backend.Controllers;

[ApiController, Authorize, Route("api/conversations")]
public sealed class ConversationsController(MarketplaceStore store, UserService users, AttachmentScanner scanner) : ControllerBase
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
        if (string.IsNullOrWhiteSpace(input.Text) && (input.AttachmentIds is null || input.AttachmentIds.Count == 0))
            return BadRequest("Enter a message or attach a file.");
        if (input.AttachmentIds is null || input.AttachmentIds.Count > 5 || input.AttachmentIds.Distinct().Count() != input.AttachmentIds.Count)
            return BadRequest("At most five unique attachments are allowed.");
        foreach (var attachment in input.AttachmentIds)
        {
            if (!ObjectId.TryParse(attachment, out var fileId)) return BadRequest("Invalid attachment.");
            var file = await store.FileMetadata.Find(new BsonDocument("_id", fileId)).FirstOrDefaultAsync(ct);
            if (file is null || !file.TryGetValue("metadata", out var metadata) ||
                metadata["conversationId"].AsString != id || metadata["senderId"].AsString != User.UserId() ||
                metadata["clientMessageId"].AsString != clientId.ToString("N"))
                return BadRequest("Attachment does not belong to this draft.");
        }
        var recipient = conversation.BuyerId == User.UserId() ? conversation.SellerId : conversation.BuyerId;
        var message = new ChatMessage
        {
            ConversationId = id, ClientMessageId = clientId.ToString("N"), SenderId = User.UserId(),
            RecipientId = recipient, Text = input.Text?.Trim() ?? "", AttachmentIds = input.AttachmentIds,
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

    [HttpPost("{id}/attachments"), RequestSizeLimit(11 * 1024 * 1024), EnableRateLimiting("marketplace")]
    public async Task<IActionResult> Upload(string id, [FromForm] UploadInput input, CancellationToken ct)
    {
        var conversation = await OwnConversation(id, ct);
        if (conversation is null) return NotFound();
        if (conversation.BlockedBy is not null) return Conflict(new { message = "This conversation is blocked." });
        if (!Guid.TryParse(input.ClientMessageId, out var clientId) || input.File is null ||
            input.File.Length is < 1 or > 10 * 1024 * 1024) return BadRequest("Invalid attachment.");
        await using var stream = new MemoryStream();
        await input.File.CopyToAsync(stream, ct);
        var bytes = stream.ToArray();
        var mime = AttachmentScanner.Mime(bytes);
        if (mime is null) return BadRequest("Only JPEG, PNG, WebP, and unencrypted PDF files are allowed.");
        var clean = await scanner.IsCleanAsync(bytes, ct);
        if (clean is null) return StatusCode(503, new { message = "Attachment scanning is unavailable." });
        if (!clean.Value) return BadRequest("Attachment failed a security scan.");
        var fileId = ObjectId.GenerateNewId();
        await store.Files.UploadFromBytesAsync(
            fileId, Path.GetFileName(input.File.FileName), bytes, new GridFSUploadOptions
            {
                Metadata = new BsonDocument
                {
                    ["conversationId"] = id, ["senderId"] = User.UserId(),
                    ["clientMessageId"] = clientId.ToString("N"), ["mime"] = mime,
                    ["stagedAtUtc"] = DateTime.UtcNow
                }
            }, ct);
        return Ok(new { id = fileId.ToString(), mime });
    }

    [HttpGet("{id}/attachments/{fileId}")]
    public async Task<IActionResult> Download(string id, string fileId, CancellationToken ct)
    {
        if (await OwnConversation(id, ct) is null || !ObjectId.TryParse(fileId, out var objectId)) return NotFound();
        if (!await store.Messages.Find(x => x.ConversationId == id && x.AttachmentIds.Contains(fileId)).AnyAsync(ct)) return NotFound();
        var metadata = await store.FileMetadata.Find(new BsonDocument("_id", objectId)).FirstOrDefaultAsync(ct);
        if (metadata is null) return NotFound();
        var mime = metadata["metadata"]["mime"].AsString;
        var bytes = await store.Files.DownloadAsBytesAsync(objectId, cancellationToken: ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(bytes, mime, mime == "application/pdf" ? "document.pdf" : null);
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
    public List<string> AttachmentIds { get; set; } = [];
}
public sealed class UploadInput
{
    [Required] public string ClientMessageId { get; set; } = "";
    [Required] public IFormFile? File { get; set; }
}
