using System.Text.Json;
using backend.Models;
using MongoDB.Driver;

namespace backend.Services;

public sealed class LocationService
{
    private readonly CityCatalog _catalog;
    private readonly FacilityMarker[] _facilities;
    private readonly TimeProvider _clock;

    public LocationService(IHostEnvironment environment, TimeProvider clock)
        : this(Path.Combine(environment.ContentRootPath, "Locations", "cities.v1.json"),
            Path.Combine(environment.ContentRootPath, "Locations", "facilities.v1.geojson"), clock) { }

    internal LocationService(string cityPath, string facilityPath, TimeProvider clock)
    {
        _clock = clock;
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        _catalog = JsonSerializer.Deserialize<CityCatalog>(File.ReadAllText(cityPath), options)
            ?? throw new InvalidOperationException("The city catalog could not be loaded.");
        ValidateCatalog();
        _facilities = LoadFacilities(facilityPath);
    }

    public string Version => _catalog.Version;
    public IReadOnlyList<CityOption> Cities => _catalog.Cities.Select(ToOption).OrderBy(x => x.Name).ToArray();

    public SupportedCity? Find(string? id) => string.IsNullOrWhiteSpace(id) ? null :
        _catalog.Cities.FirstOrDefault(x => x.Id.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase));

    public SupportedCity? MatchText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var normalized = Normalize(text);
        var matches = _catalog.Cities.Where(city => city.Aliases.Append(city.Name)
            .Any(alias => ContainsTerm(normalized, Normalize(alias)))).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public CityResolution Resolve(double latitude, double longitude, double accuracyMeters)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude is < -90 or > 90 ||
            longitude is < -180 or > 180 || !double.IsFinite(accuracyMeters) || accuracyMeters is < 0 or > 50_000)
            return new("invalid", null, false, "The location reading is invalid or too imprecise. Choose a city manually.");
        var matches = _catalog.Cities.Where(city => PointInPolygon(latitude, longitude, city.Boundary)).ToArray();
        if (matches.Length == 1)
            return new("matched", ToOption(matches[0]), true, $"We found {matches[0].Name}. Confirm before viewing cars.");
        return matches.Length > 1
            ? new("ambiguous", null, false, "Your location overlaps more than one supported city. Choose a city manually.")
            : new("unsupported", null, false, "We do not support this location yet. Choose a supported city manually.");
    }

    public IReadOnlyList<FacilityMarker> Facilities(string cityId)
    {
        var city = Find(cityId);
        if (city is null) return [];
        var now = _clock.GetUtcNow().UtcDateTime;
        return _facilities.Where(x => x.CityId.Equals(city.Id, StringComparison.OrdinalIgnoreCase))
            .Select(x => x with
            {
                PotentiallyOutdated = now - x.ImportedAtUtc > TimeSpan.FromDays(30),
                DistanceFromCityCenterKm = Math.Round(DistanceKm(city.Center, x.Latitude, x.Longitude), 1)
            })
            .OrderByDescending(x => x.PlatformVerified).ThenBy(x => x.DistanceFromCityCenterKm).ThenBy(x => x.Name).ToArray();
    }

    internal static double DistanceKm(GeoPoint start, double latitude, double longitude)
    {
        const double radians = Math.PI / 180;
        var deltaLatitude = (latitude - start.Latitude) * radians;
        var deltaLongitude = (longitude - start.Longitude) * radians;
        var haversine = Math.Pow(Math.Sin(deltaLatitude / 2), 2) + Math.Cos(start.Latitude * radians) *
            Math.Cos(latitude * radians) * Math.Pow(Math.Sin(deltaLongitude / 2), 2);
        return 2 * 6371.0088 * Math.Asin(Math.Sqrt(Math.Clamp(haversine, 0d, 1d)));
    }

    private void ValidateCatalog()
    {
        if (string.IsNullOrWhiteSpace(_catalog.Version) || _catalog.Cities.Count == 0 ||
            _catalog.Cities.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _catalog.Cities.Count)
            throw new InvalidOperationException("The city catalog is invalid.");
        foreach (var city in _catalog.Cities)
            if (string.IsNullOrWhiteSpace(city.Id) || string.IsNullOrWhiteSpace(city.Name) ||
                string.IsNullOrWhiteSpace(city.PricingRegionId) || city.Boundary.Count < 4)
                throw new InvalidOperationException($"City '{city.Id}' is incomplete.");
    }

    private static FacilityMarker[] LoadFacilities(string path)
    {
        if (!File.Exists(path)) return [];
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var list = new List<FacilityMarker>();
        foreach (var feature in document.RootElement.GetProperty("features").EnumerateArray())
        {
            var properties = feature.GetProperty("properties");
            var coordinates = feature.GetProperty("geometry").GetProperty("coordinates");
            var imported = properties.GetProperty("importedAtUtc").GetDateTime().ToUniversalTime();
            list.Add(new(
                properties.GetProperty("id").GetString()!, properties.GetProperty("cityId").GetString()!,
                properties.GetProperty("name").GetString()!, properties.GetProperty("category").GetString()!,
                properties.GetProperty("address").GetString() ?? "", coordinates[1].GetDouble(), coordinates[0].GetDouble(),
                properties.GetProperty("platformVerified").GetBoolean(), properties.GetProperty("sourceName").GetString()!,
                properties.GetProperty("sourceUrl").GetString()!, imported, false));
        }
        return list.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToArray();
    }

    private static bool PointInPolygon(double latitude, double longitude, IReadOnlyList<GeoPoint> polygon)
    {
        var inside = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var j = i == 0 ? polygon.Count - 1 : i - 1;
            var a = polygon[i]; var b = polygon[j];
            if ((a.Latitude > latitude) != (b.Latitude > latitude) &&
                longitude < (b.Longitude - a.Longitude) * (latitude - a.Latitude) /
                (b.Latitude - a.Latitude) + a.Longitude) inside = !inside;
        }
        return inside;
    }

    private static string Normalize(string value) => string.Join(' ', value.Trim().ToLowerInvariant()
        .Split([' ', ',', '-', '_'], StringSplitOptions.RemoveEmptyEntries));
    private static bool ContainsTerm(string text, string term) => text.Equals(term, StringComparison.Ordinal) ||
        text.StartsWith(term + " ", StringComparison.Ordinal) || text.EndsWith(" " + term, StringComparison.Ordinal) ||
        text.Contains(" " + term + " ", StringComparison.Ordinal);
    private static CityOption ToOption(SupportedCity city) =>
        new(city.Id, city.Name, city.State, city.PricingRegionId, city.Center, city.Aliases);
}

public sealed class LocationDataInitializer(MarketplaceStore store, LocationService locations,
    CarSearchService search, ILogger<LocationDataInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await store.Cars.Indexes.CreateOneAsync(new CreateIndexModel<Car>(
            Builders<Car>.IndexKeys.Ascending(x => x.CityId).Descending(x => x.PublishedAtUtc)),
            cancellationToken: cancellationToken);
        var unresolved = await store.Cars.Find(x => x.CityId == null || x.CityId == "").ToListAsync(cancellationToken);
        var updated = 0;
        foreach (var car in unresolved)
        {
            var city = locations.MatchText(car.Location);
            if (city is null || car.Id is null) continue;
            var result = await store.Cars.UpdateOneAsync(x => x.Id == car.Id && (x.CityId == null || x.CityId == ""),
                Builders<Car>.Update.Set(x => x.CityId, city.Id), cancellationToken: cancellationToken);
            updated += (int)result.ModifiedCount;
        }
        var remaining = unresolved.Count - updated;
        logger.LogInformation("City catalog {Version} initialized; backfilled {Updated} listings and left {Unresolved} unresolved",
            locations.Version, updated, remaining);
        if (updated > 0) search.Invalidate();
    }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
