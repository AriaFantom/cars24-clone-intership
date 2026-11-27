using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace backend.Models;

public sealed class CarSearchRequest
{
    [FromQuery(Name = "q"), StringLength(120)] public string? Query { get; set; }
    public List<string> Brand { get; set; } = [];
    public List<string> Model { get; set; } = [];
    public List<string> Fuel { get; set; } = [];
    public List<string> Transmission { get; set; } = [];
    public List<string> BodyType { get; set; } = [];
    public List<string> Owner { get; set; } = [];
    public List<string> Location { get; set; } = [];
    public List<string> Category { get; set; } = [];
    [Range(0, 1_000_000_000)] public long? MinPrice { get; set; }
    [Range(0, 1_000_000_000)] public long? MaxPrice { get; set; }
    [Range(1886, 2100)] public int? MinYear { get; set; }
    [Range(1886, 2100)] public int? MaxYear { get; set; }
    [Range(0, int.MaxValue)] public int? MinKm { get; set; }
    [Range(0, int.MaxValue)] public int? MaxKm { get; set; }
    public string Sort { get; set; } = "relevance";
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 48)] public int PageSize { get; set; } = 24;
    public string? RegionId { get; set; }
    public string? CityId { get; set; }
}

public sealed record CarSearchItem(Car Car, double Score, string MatchTier,
    IReadOnlyList<string> Mismatches);

public sealed record CarSearchFacets(
    IReadOnlyList<string> Brands,
    IReadOnlyList<string> Models,
    IReadOnlyList<string> Fuels,
    IReadOnlyList<string> Transmissions,
    IReadOnlyList<string> BodyTypes,
    IReadOnlyList<string> Owners,
    IReadOnlyList<string> Locations,
    IReadOnlyList<string> Categories);

public sealed record CarSearchResponse(
    IReadOnlyList<CarSearchItem> Results,
    IReadOnlyList<CarSearchItem> SimilarCars,
    int ExactMatchTotal,
    int Page,
    int PageSize,
    int TotalPages,
    string Sort,
    CarSearchFacets Filters,
    DateTime SnapshotAtUtc,
    string RankingVersion);

public sealed record CarSuggestion(string Text, string Type, string Highlight);

public sealed record CarSuggestionsResponse(
    IReadOnlyList<CarSuggestion> Suggestions,
    DateTime SnapshotAtUtc);

