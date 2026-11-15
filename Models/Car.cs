using System.ComponentModel.DataAnnotations;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend.Models;

public sealed class CarSpecs
{
    [Range(1886, 2100)] public int Year { get; set; }
    [Range(0, int.MaxValue)] public int Km { get; set; }
    [Required] public string Fuel { get; set; } = string.Empty;
    [Required] public string Transmission { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Insurance { get; set; } = string.Empty;
}

public sealed class Car
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SellerId { get; set; }

    [Required] public string Title { get; set; } = string.Empty;
    [Required] public string Brand { get; set; } = string.Empty;
    [Required] public string Model { get; set; } = string.Empty;
    public string Variant { get; set; } = string.Empty;
    [Range(0, long.MaxValue)] public long Price { get; set; }
    [Range(0, long.MaxValue)] public long? Emi { get; set; }
    [Required] public string Location { get; set; } = string.Empty;
    public string? CityId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string BodyType { get; set; } = string.Empty;
    public bool? IsOffRoad { get; set; }
    public AutomaticPricingSettings PricingSettings { get; set; } = new();
    [Required] public CarSpecs Specs { get; set; } = new();
    public List<string> Images { get; set; } = [];
    public List<string> Features { get; set; } = [];
    public List<string> Highlights { get; set; } = [];
    public DateTime? PublishedAtUtc { get; set; }
    public int Version { get; set; }
    public bool IsSold { get; set; }
    public DateTime? SoldAtUtc { get; set; }
    public string? ApprovedDealId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public List<PendingNotice> PendingNotices { get; set; } = [];
    [BsonIgnore]
    public backend.Services.MaintenanceSummary? Maintenance { get; set; }
    [BsonIgnore]
    public RegionalPriceSummary? Pricing { get; set; }
}
