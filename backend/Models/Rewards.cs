using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend.Models;

public sealed class ReferralAttribution
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string ReferredUserId { get; set; } = "";
    public string ReferrerUserId { get; set; } = "";
    public string ReferralCodeSnapshot { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class DealCompletion
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string CarId { get; set; } = "";
    public string BuyerId { get; set; } = "";
    public string SellerId { get; set; } = "";
    public string SourceType { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string ProposedByUserId { get; set; } = "";
    public DateTime? BuyerConfirmedAtUtc { get; set; }
    public DateTime? SellerConfirmedAtUtc { get; set; }
    public string Status { get; set; } = "PendingConfirmations";
    public int Version { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecidedByUserId { get; set; }
    public string? ReviewNote { get; set; }
    public string? ExternalReference { get; set; }
    public DateTime? ReversedAtUtc { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public List<PendingNotice> PendingNotices { get; set; } = [];
}

public sealed class RewardClaim
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string ReferredUserId { get; set; } = "";
    public string ReferrerUserId { get; set; } = "";
    public string DealId { get; set; } = "";
    public int PointsEach { get; set; }
    public string Status { get; set; } = "Awarded";
    public DateTime AwardedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReversedAtUtc { get; set; }
}

public sealed class PointsWallet
{
    [BsonId] public string UserId { get; set; } = "";
    public int Balance { get; set; }
    public int LifetimeEarned { get; set; }
    public int Version { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class WalletLedgerEntry
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string EventKey { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Type { get; set; } = "";
    public int Amount { get; set; }
    public string Reason { get; set; } = "";
    public string RelatedType { get; set; } = "";
    public string RelatedId { get; set; } = "";
    public int BalanceAfter { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ServiceVoucher
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string UserId { get; set; } = "";
    public string RequestKey { get; set; } = "";
    public string ServiceId { get; set; } = "";
    public string CatalogVersion { get; set; } = "";
    public string NameSnapshot { get; set; } = "";
    public string DescriptionSnapshot { get; set; } = "";
    public string FulfillmentInstructionsSnapshot { get; set; } = "";
    public int PointsCost { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecidedByUserId { get; set; }
    public string? DecisionNote { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public List<PendingNotice> PendingNotices { get; set; } = [];
}

public sealed class RewardAuditEvent
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string ActorUserId { get; set; } = "";
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? ExternalReference { get; set; }
    public string FromState { get; set; } = "";
    public string ToState { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ServiceCatalog
{
    public string Version { get; set; } = "v1";
    public List<ServiceCatalogItem> Services { get; set; } = [];
}

public sealed class ServiceCatalogItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int PointCost { get; set; }
    public string FulfillmentInstructions { get; set; } = "";
    public bool Enabled { get; set; }
}
