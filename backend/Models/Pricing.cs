using System.ComponentModel.DataAnnotations;

namespace backend.Models;

public sealed class AutomaticPricingSettings
{
    public bool Enabled { get; set; }
    [Range(1, 1_000_000_000)] public long? MinimumPrice { get; set; }
    [Range(1, 1_000_000_000)] public long? MaximumPrice { get; set; }
}

public sealed class RegionalPriceSummary
{
    public string Status { get; set; } = "available";
    public long BasePrice { get; set; }
    public long RecommendedPrice { get; set; }
    public long EffectivePrice { get; set; }
    public bool AutomationEnabled { get; set; }
    public bool ConstrainedBySellerLimits { get; set; }
    public long? SellerMinimumPrice { get; set; }
    public long? SellerMaximumPrice { get; set; }
    public string BodyType { get; set; } = "Unknown";
    public bool IsOffRoad { get; set; }
    public string? RegionId { get; set; }
    public string RegionName { get; set; } = "Listing region";
    public string RegionSource { get; set; } = "listing";
    public bool RegionConfirmationRequired { get; set; }
    public decimal Multiplier { get; set; } = 1m;
    public List<PriceAdjustment> Adjustments { get; set; } = [];
    public FuelMarketContext? Fuel { get; set; }
    public DateTime CalculatedAtUtc { get; set; }
    public string RulesVersion { get; set; } = "";
    public string Methodology { get; set; } = "";
}

public sealed record PriceAdjustment(string Code, string Label, decimal Percent);

public sealed record FuelMarketContext
{
    public string LocationName { get; init; } = "";
    public string LocationType { get; init; } = "state";
    public decimal? PetrolPrice { get; set; }
    public decimal? DieselPrice { get; set; }
    public DateTime? SourceUpdatedAtUtc { get; set; }
    public bool Stale { get; set; }
    public string SourceName { get; set; } = "API Mitra";
    public string SourceUrl { get; set; } = "https://docs.apimitra.in/fuel/overview/";
}

public sealed record PricingQuotePayload(
    string CarId, string UserId, string RegionId, long EffectivePrice,
    int ListingVersion, string RulesVersion, DateTime IssuedAtUtc, DateTime ExpiresAtUtc);

