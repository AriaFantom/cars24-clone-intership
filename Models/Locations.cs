using System.ComponentModel.DataAnnotations;

namespace backend.Models;

public sealed class CityCatalog
{
    public string Version { get; set; } = "";
    public string Source { get; set; } = "";
    public List<SupportedCity> Cities { get; set; } = [];
}

public sealed class SupportedCity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string State { get; set; } = "";
    public string PricingRegionId { get; set; } = "";
    public List<string> Aliases { get; set; } = [];
    public GeoPoint Center { get; set; } = new();
    public List<GeoPoint> Boundary { get; set; } = [];
}

public sealed class GeoPoint
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

public sealed class ResolveCityRequest
{
    [Range(-90, 90)] public double Latitude { get; set; }
    [Range(-180, 180)] public double Longitude { get; set; }
    [Range(0, 50_000)] public double AccuracyMeters { get; set; }
}

public sealed record CityOption(string Id, string Name, string State, string PricingRegionId,
    GeoPoint Center, IReadOnlyList<string> Aliases);
public sealed record CityResolution(string Status, CityOption? City, bool ConfirmationRequired, string Message);
public sealed record FacilityMarker(string Id, string CityId, string Name, string Category, string Address,
    double Latitude, double Longitude, bool PlatformVerified, string SourceName, string SourceUrl,
    DateTime ImportedAtUtc, bool PotentiallyOutdated, double? DistanceFromCityCenterKm = null);
