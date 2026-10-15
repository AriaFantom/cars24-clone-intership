using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend.Models;

public sealed class Booking
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string CarId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public DateTime PreferredAtUtc { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public bool LoanRequired { get; set; }
    public long? DownPayment { get; set; }
    public long? QuotedAskingPrice { get; set; }
    public string? PricingRegionId { get; set; }
    public DateTime? QuoteExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
