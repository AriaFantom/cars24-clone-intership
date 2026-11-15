using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend.Models;

public sealed class PendingNotice
{
    public string EventId { get; set; } = Guid.NewGuid().ToString("N");
    public string RecipientId { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string EntityKey { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Offer
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string CarId { get; set; } = "";
    public string BuyerId { get; set; } = "";
    public string SellerId { get; set; } = "";
    public long Amount { get; set; }
    public long? QuotedAskingPrice { get; set; }
    public string? PricingRegionId { get; set; }
    public DateTime? QuoteExpiresAtUtc { get; set; }
    public string Status { get; set; } = "Pending";
    public int Version { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<OfferHistory> History { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public List<PendingNotice> PendingNotices { get; set; } = [];
}

public sealed record OfferHistory(long Amount, string Status, DateTime AtUtc);

public sealed class SavedCar
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string UserId { get; set; } = "";
    public string CarId { get; set; } = "";
    public DateTime SavedAtUtc { get; set; } = DateTime.UtcNow;
    public string? PricingRegionId { get; set; }
    public long? LastEffectivePrice { get; set; }
    public string? LastRulesVersion { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public List<PendingNotice> PendingNotices { get; set; } = [];
}

public sealed class Conversation
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string CarId { get; set; } = "";
    public string BuyerId { get; set; } = "";
    public string SellerId { get; set; } = "";
    public string? BlockedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ChatMessage
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string ConversationId { get; set; } = "";
    public string ClientMessageId { get; set; } = "";
    public string SenderId { get; set; } = "";
    public string RecipientId { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAtUtc { get; set; }
    public List<string> AttachmentIds { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public List<PendingNotice> PendingNotices { get; set; } = [];
}

public sealed class NotificationRecord
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string EventId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string EntityKey { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
    public bool InAppEnabled { get; set; }
    public bool PushPrepared { get; set; }
}

public sealed class NotificationPreferences
{
    [BsonId] public string UserId { get; set; } = "";
    public Dictionary<string, bool> InApp { get; set; } = new()
    {
        ["appointment"] = true, ["offer"] = true, ["priceDrop"] = true, ["message"] = true, ["rewards"] = true
    };
    public Dictionary<string, bool> Push { get; set; } = new()
    {
        ["appointment"] = false, ["offer"] = false, ["priceDrop"] = false, ["message"] = false, ["rewards"] = false
    };
    public bool PushPaused { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTime PushResumedAtUtc { get; set; } = DateTime.MinValue;
    [System.Text.Json.Serialization.JsonIgnore] public Dictionary<string, DateTime> InAppEnabledSince { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public Dictionary<string, DateTime> PushEnabledSince { get; set; } = [];
    public bool QuietHoursEnabled { get; set; }
    public string QuietStart { get; set; } = "22:00";
    public string QuietEnd { get; set; } = "08:00";
    public string TimeZone { get; set; } = "Asia/Kolkata";
}

public sealed class PushDevice
{
    [BsonId] public string InstallationId { get; set; } = "";
    public string UserId { get; set; } = "";
    public DateTime LastSeenAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class PushDelivery
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string NotificationId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string InstallationId { get; set; } = "";
    public string Category { get; set; } = "";
    public string EntityKey { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LeaseUntilUtc { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "Pending";
}
