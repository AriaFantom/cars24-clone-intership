using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using backend.Models;
using MaxMind.GeoIP2;
using Microsoft.AspNetCore.DataProtection;
using MongoDB.Driver;

namespace backend.Services;

public sealed class RegionalPricingService
{
    private readonly PricingRules _rules;
    private readonly TimeProvider _clock;
    private readonly FuelPriceService _fuel;
    private readonly IConfiguration _configuration;

    public RegionalPricingService(IHostEnvironment environment, TimeProvider clock,
        FuelPriceService fuel, IConfiguration configuration)
        : this(Path.Combine(environment.ContentRootPath, "Pricing", "rules.v1.json"), clock, fuel, configuration)
    { }

    public RegionalPricingService(string rulesPath, TimeProvider clock,
        FuelPriceService fuel, IConfiguration configuration)
    {
        _clock = clock;
        _fuel = fuel;
        _configuration = configuration;
        _rules = JsonSerializer.Deserialize<PricingRules>(File.ReadAllText(rulesPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Pricing rules could not be loaded.");
        if (_rules.Regions.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _rules.Regions.Count)
            throw new InvalidOperationException("Pricing region IDs must be unique.");
    }

    public IReadOnlyList<PricingRegionOption> Regions => _rules.Regions
        .Select(x => new PricingRegionOption(x.Id, x.Name, false, x.Id, false))
        .Concat(_rules.CityOverrides.Select(x => new PricingRegionOption(CityId(x.Name),
            x.Name + ", " + _rules.Regions.First(r => r.Id == x.RegionId).Name,
            true, x.RegionId, x.HillMarket)))
        .OrderBy(x => x.Name).ToArray();
    public string RulesVersion => _rules.Version;

    public bool IsValidRegion(string? regionId) => regionId is not null &&
        Regions.Any(x => x.Id.Equals(regionId, StringComparison.OrdinalIgnoreCase));

    public RegionResolution Resolve(string? explicitRegionId, IPAddress? address, string? listingLocation)
    {
        if (IsValidRegion(explicitRegionId))
            return FromId(explicitRegionId!, "selected", false);
        var fromIp = ResolveIp(address);
        if (fromIp is not null) return fromIp;
        var listingCity = FindCity(listingLocation);
        if (listingCity is not null)
            return FromId(CityId(listingCity.Name), "listing", false);
        var listing = ResolveText(listingLocation);
        return listing is null
            ? new(null, "Unadjusted", "none", false, false)
            : new(listing.Id, listing.Name, "listing", false, IsHillCity(listingLocation));
    }

    public RegionResolution ResolveSaved(string? regionId, string? listingLocation) =>
        IsValidRegion(regionId) ? FromId(regionId!, "saved", false) :
        Resolve(null, null, listingLocation);

    public async Task<RegionalPriceSummary> EstimateAsync(Car car, RegionResolution region, CancellationToken ct)
    {
        var result = Calculate(car, region);
        var option = region.Id is null ? null : Regions.FirstOrDefault(x => x.Id == region.Id);
        var regionRule = option is null ? null : _rules.Regions.FirstOrDefault(x => x.Id == option.ParentRegionId);
        var city = option?.IsCity == true ? _rules.CityOverrides.First(x => CityId(x.Name) == option.Id).Name : null;
        result.Fuel = regionRule is null ? null : await _fuel.GetAsync(regionRule, city, ct);
        return result;
    }

    public RegionalPriceSummary Calculate(Car car, RegionResolution region)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var adjustments = new List<PriceAdjustment>();
        var classification = Classify(car);
        var local = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "Asia/Kolkata");
        var option = region.Id is null ? null : Regions.FirstOrDefault(x => x.Id == region.Id);
        var regionRule = option is null ? null : _rules.Regions.FirstOrDefault(x => x.Id == option.ParentRegionId);
        var months = regionRule?.MonsoonMonths ?? _rules.DefaultMonsoonMonths;
        var suvLike = classification.BodyType.Equals("SUV", StringComparison.OrdinalIgnoreCase) || classification.OffRoad;
        if (regionRule is not null && suvLike && months.Contains(local.Month))
            adjustments.Add(new("monsoon", "SUV/off-road seasonal planning adjustment", _rules.SuvMonsoonPercent));
        if (regionRule is not null && suvLike && region.HillMarket)
            adjustments.Add(new("hill-market", "SUV/off-road hill-market planning adjustment", _rules.HillMarketPercent));

        var multiplier = 1m;
        foreach (var adjustment in adjustments) multiplier *= 1m + adjustment.Percent / 100m;
        var cap = _rules.MaximumAbsolutePercent / 100m;
        multiplier = Math.Clamp(multiplier, 1m - cap, 1m + cap);
        var recommended = RoundToThousand(car.Price * multiplier);
        var effective = car.Price;
        var constrained = false;
        if (car.PricingSettings.Enabled && car.PricingSettings.MinimumPrice is { } minimum &&
            car.PricingSettings.MaximumPrice is { } maximum)
        {
            effective = Math.Clamp(recommended, minimum, maximum);
            constrained = effective != recommended;
        }
        return new RegionalPriceSummary
        {
            BasePrice = car.Price, RecommendedPrice = recommended, EffectivePrice = effective,
            AutomationEnabled = car.PricingSettings.Enabled,
            ConstrainedBySellerLimits = constrained, RegionId = region.Id,
            SellerMinimumPrice = car.PricingSettings.MinimumPrice,
            SellerMaximumPrice = car.PricingSettings.MaximumPrice,
            BodyType = classification.BodyType, IsOffRoad = classification.OffRoad,
            RegionName = region.Name, RegionSource = region.Source,
            RegionConfirmationRequired = region.ConfirmationRequired,
            Multiplier = multiplier, Adjustments = adjustments, Fuel = null,
            CalculatedAtUtc = now, RulesVersion = _rules.Version,
            Methodology = "Regional and seasonal adjustments are transparent platform planning assumptions, not measured demand or a guaranteed sale value. Fuel prices are informational and do not change this recommendation."
        };
    }

    public VehicleClassification Classify(Car car)
    {
        if (!string.IsNullOrWhiteSpace(car.BodyType))
            return new(car.BodyType, car.IsOffRoad == true);
        var model = _rules.ModelClassifications.FirstOrDefault(x =>
            x.Brand.Equals(car.Brand, StringComparison.OrdinalIgnoreCase) &&
            x.Model.Equals(car.Model, StringComparison.OrdinalIgnoreCase));
        return model is null ? new("Unknown", false) : new(model.BodyType, model.OffRoad);
    }

    public PricingRegion? ResolveText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var city = FindCity(text);
        if (city is not null) return _rules.Regions.First(x => x.Id == city.RegionId);
        return _rules.Regions.FirstOrDefault(x =>
            text.Contains(x.Name, StringComparison.OrdinalIgnoreCase));
    }

    private RegionResolution? ResolveIp(IPAddress? address)
    {
        if (address is null || IPAddress.IsLoopback(address) || IsPrivate(address)) return null;
        var path = _configuration["Pricing:GeoLiteDatabasePath"];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) ||
            _clock.GetUtcNow().UtcDateTime - File.GetLastWriteTimeUtc(path) > TimeSpan.FromDays(35)) return null;
        try
        {
            using var reader = new DatabaseReader(path);
            var response = reader.City(address);
            if (!string.Equals(response.Country.IsoCode, "IN", StringComparison.OrdinalIgnoreCase)) return null;
            var subdivision = response.MostSpecificSubdivision.Name;
            var city = response.City.Name;
            var cityRule = FindCity(city);
            if (cityRule is not null) return FromId(CityId(cityRule.Name), "ip", true);
            var region = ResolveText(subdivision);
            return region is null ? null : new(region.Id, region.Name, "ip", true, false);
        }
        catch { return null; }
    }

    private RegionResolution FromId(string id, string source, bool confirmationRequired)
    {
        var option = Regions.First(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        return new(option.Id, option.Name, source, confirmationRequired, option.HillMarket);
    }

    private bool IsHillCity(string? text) => !string.IsNullOrWhiteSpace(text) &&
        _rules.CityOverrides.Any(x => x.HillMarket && text.Contains(x.Name, StringComparison.OrdinalIgnoreCase));
    private CityPricingOverride? FindCity(string? text) => string.IsNullOrWhiteSpace(text) ? null :
        _rules.CityOverrides.FirstOrDefault(x => text.Contains(x.Name, StringComparison.OrdinalIgnoreCase));
    private static string CityId(string name) => "city-" + name.ToLowerInvariant().Replace(' ', '-');

    private static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.Equals(IPAddress.IPv6None);
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || b[0] == 169 && b[1] == 254 ||
            b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168;
    }

    private static long RoundToThousand(decimal value) =>
        (long)(Math.Round(value / 1000m, MidpointRounding.AwayFromZero) * 1000m);
}

public sealed record RegionResolution(string? Id, string Name, string Source,
    bool ConfirmationRequired, bool HillMarket);
public sealed record PricingRegionOption(string Id, string Name, bool IsCity,
    string ParentRegionId, bool HillMarket);
public sealed record VehicleClassification(string BodyType, bool OffRoad);
public sealed class PricingRegion
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<int>? MonsoonMonths { get; set; }
}
public sealed class CityPricingOverride
{
    public string Name { get; set; } = "";
    public string RegionId { get; set; } = "";
    public bool HillMarket { get; set; }
}
public sealed class PricingRules
{
    public string Version { get; set; } = "";
    public List<int> DefaultMonsoonMonths { get; set; } = [];
    public decimal SuvMonsoonPercent { get; set; }
    public decimal HillMarketPercent { get; set; }
    public decimal MaximumAbsolutePercent { get; set; }
    public List<PricingRegion> Regions { get; set; } = [];
    public List<CityPricingOverride> CityOverrides { get; set; } = [];
    public List<ModelClassification> ModelClassifications { get; set; } = [];
}
public sealed class ModelClassification
{
    public string Brand { get; set; } = "";
    public string Model { get; set; } = "";
    public string BodyType { get; set; } = "";
    public bool OffRoad { get; set; }
}

public sealed class FuelPriceService(IHttpClientFactory clients, TimeProvider clock, ILogger<FuelPriceService> logger)
{
    private sealed record CachedFuel(DateTimeOffset RefreshAt, FuelMarketContext? State,
        IReadOnlyDictionary<string, FuelMarketContext> Cities);

    private readonly ConcurrentDictionary<string, CachedFuel> _cache = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _refreshLocks = new();

    public async Task<FuelMarketContext?> GetAsync(PricingRegion region, string? city, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!_cache.TryGetValue(region.Id, out var cached) || cached.RefreshAt <= now)
        {
            var gate = _refreshLocks.GetOrAdd(region.Id, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct);
            try
            {
                now = clock.GetUtcNow();
                if (!_cache.TryGetValue(region.Id, out cached) || cached.RefreshAt <= now)
                    _cache[region.Id] = cached = await RefreshAsync(region, cached, now, ct);
            }
            finally { gate.Release(); }
        }

        var local = city is not null && cached.Cities.TryGetValue(FuelCityKey(city), out var observation)
            ? observation with { LocationName = city }
            : null;
        if (local is not null && IsFresh(local, now)) return local;
        var best = cached.State is not null && IsFresh(cached.State, now) ? cached.State : local ?? cached.State;
        return best is null ? null : best with { Stale = !IsFresh(best, now) };
    }

    private async Task<CachedFuel> RefreshAsync(PricingRegion region, CachedFuel? previous, DateTimeOffset now,
        CancellationToken ct)
    {
        try
        {
            using var client = clients.CreateClient("fuel-prices");
            using var response = await client.GetAsync("fuel?state=" + Uri.EscapeDataString(region.Name), ct);
            var nextDay = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(nextDay, null, new Dictionary<string, FuelMarketContext>());
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter?.Date ??
                    now.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromHours(1));
                return CarryForward(previous, retry > now ? retry : now.AddMinutes(10));
            }
            response.EnsureSuccessStatusCode();
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a fuel response object.");

            var result = root;
            if (root.TryGetProperty("data", out var data))
            {
                if (data.ValueKind == JsonValueKind.Object) result = data;
                else if (data.ValueKind == JsonValueKind.Array && data.GetArrayLength() == 1 &&
                    data[0].ValueKind == JsonValueKind.Object) result = data[0];
            }
            var price = result.TryGetProperty("price", out var statePrice) ? statePrice : result;
            var state = ReadObservation(price, region.Name, "state",
                ReadDate(result, "updated_at") ?? ReadDate(root, "updated_at"));
            var cities = new Dictionary<string, FuelMarketContext>(StringComparer.OrdinalIgnoreCase);
            if (result.TryGetProperty("cities", out var locations) && locations.ValueKind == JsonValueKind.Array)
            {
                foreach (var location in locations.EnumerateArray())
                {
                    if (location.ValueKind != JsonValueKind.Object ||
                        !location.TryGetProperty("location", out var name) || name.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(name.GetString())) continue;
                    var city = name.GetString()!;
                    var observed = ReadObservation(location, city, "city");
                    if (observed is not null) cities.TryAdd(FuelCityKey(city), observed);
                }
            }
            if (state is null && cities.Count == 0) throw new JsonException("Fuel response has no valid prices.");
            return new(nextDay, state, cities);
        }
        catch (Exception error) when (!ct.IsCancellationRequested &&
            error is (HttpRequestException or JsonException or TaskCanceledException))
        {
            logger.LogWarning("Fuel price refresh failed for region {RegionId}: {ErrorType}", region.Id, error.GetType().Name);
            return CarryForward(previous, now.AddMinutes(10));
        }
    }

    private static CachedFuel CarryForward(CachedFuel? previous, DateTimeOffset retryAt) =>
        previous is null ? new(retryAt, null, new Dictionary<string, FuelMarketContext>()) :
            previous with { RefreshAt = retryAt };

    private static string FuelCityKey(string name) => name.ToLowerInvariant() switch
    {
        "bengaluru" => "bangalore",
        "gurugram" => "gurgaon",
        var key => key
    };

    private static bool IsFresh(FuelMarketContext value, DateTimeOffset now) =>
        value.SourceUpdatedAtUtc is { } observed && now.UtcDateTime - observed <= TimeSpan.FromHours(48) &&
        observed - now.UtcDateTime <= TimeSpan.FromMinutes(5);

    private static FuelMarketContext? ReadObservation(JsonElement node, string location, string type,
        DateTime? reportedUpdate = null)
    {
        if (node.ValueKind != JsonValueKind.Object) return null;
        var petrol = ReadPrice(node, "petrol");
        var diesel = ReadPrice(node, "diesel");
        return petrol is null && diesel is null ? null : new FuelMarketContext
        {
            PetrolPrice = petrol, DieselPrice = diesel, LocationName = location, LocationType = type,
            SourceUpdatedAtUtc = ReadDate(node, "updated_at") ?? reportedUpdate
        };
    }

    private static decimal? ReadPrice(JsonElement node, string name) =>
        node.TryGetProperty(name, out var fuel) && fuel.ValueKind == JsonValueKind.Object &&
        fuel.TryGetProperty("price", out var price) && price.ValueKind == JsonValueKind.Number &&
        price.TryGetDecimal(out var value) && value > 0 ? value : null;
    private static DateTime? ReadDate(JsonElement node, string name) =>
        node.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String &&
        DateTime.TryParse(property.GetString(), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var value) ? value : null;
}

public sealed class PricingQuoteService(IDataProtectionProvider provider, TimeProvider clock,
    RegionalPricingService pricing)
{
    private readonly IDataProtector _protector = provider.CreateProtector("Cars24.RegionalPricingQuote.v1");
    public PricingQuoteToken Create(Car car, string userId, RegionalPriceSummary estimate)
    {
        if (estimate.RegionId is null) throw new InvalidOperationException("A pricing region is required.");
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddHours(24);
        var token = _protector.Protect(JsonSerializer.Serialize(new PricingQuotePayload(car.Id!, userId,
            estimate.RegionId, estimate.EffectivePrice, car.Version, pricing.RulesVersion, now, expires)));
        return new(token, expires);
    }
    public PricingQuotePayload Validate(string token, Car car, string userId)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<PricingQuotePayload>(_protector.Unprotect(token))
                ?? throw new InvalidOperationException();
            if (payload.CarId != car.Id || payload.UserId != userId || payload.ListingVersion != car.Version ||
                payload.RulesVersion != pricing.RulesVersion || payload.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime ||
                !pricing.IsValidRegion(payload.RegionId)) throw new InvalidOperationException();
            return payload;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new InvalidOperationException("The pricing quote expired or the listing changed. Refresh the price and confirm it again.");
        }
    }
}

public sealed record PricingQuoteToken(string Token, DateTime ExpiresAtUtc);
