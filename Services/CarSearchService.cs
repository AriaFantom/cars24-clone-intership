using System.Diagnostics;
using System.Globalization;
using System.Text;
using backend.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Services;

public sealed class CarSearchService(
    MarketplaceStore store,
    RegionalPricingService pricing,
    MaintenanceEstimateService maintenance,
    TimeProvider clock,
    ILogger<CarSearchService> logger)
{
    public const string RankingVersion = "car-search-v2";
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private SearchSnapshot? _snapshot;
    private int _invalidated = 1;

    public void Invalidate() => Interlocked.Exchange(ref _invalidated, 1);

    public async Task<CarSearchResponse> SearchAsync(CarSearchRequest request,
        System.Net.IPAddress? remoteAddress, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var snapshot = await GetSnapshotAsync(ct);
        var query = SearchText.Normalize(request.Query);
        var queryTokens = SearchText.Tokens(query);
        if (queryTokens.Length > 8)
            throw new CarSearchValidationException("Search can contain at most eight words.");

        var filters = SearchFilters.From(request);
        var city = snapshot.Cities.GetValueOrDefault(request.CityId ?? "") ?? EmptyCity;
        var cityCars = city.Cars;
        var selectedRegion = request.RegionId is null ? null : pricing.Resolve(request.RegionId, remoteAddress, null);
        var now = clock.GetUtcNow().UtcDateTime;
        var evaluated = new List<EvaluatedCar>(cityCars.Length);
        foreach (var entry in cityCars)
        {
            var keyword = SearchText.Match(query, queryTokens, entry.SearchText, entry.Tokens);
            if (!keyword.IsMatch || !filters.MatchesStrictAttributes(entry)) continue;
            var region = selectedRegion ?? pricing.Resolve(null, remoteAddress, entry.Car.Location);
            var price = pricing.Calculate(entry.Car, region);
            if (!filters.MatchesPrice(price.EffectivePrice)) continue;
            evaluated.Add(new(entry, price, keyword,
                Score(keyword, filters.Alignment(entry, price.EffectivePrice), entry.Popularity, entry.PublishedAtUtc, now), [], 0, 0));
        }

        var exact = evaluated.Where(x => filters.MatchesYearAndKm(x.Entry)).ToList();
        exact = Sort(exact, request.Sort).ToList();
        var total = exact.Count;
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)request.PageSize);
        var safePage = totalPages == 0 ? 1 : Math.Min(Math.Max(1, request.Page), totalPages);
        var offset = (long)(safePage - 1) * request.PageSize;
        var page = offset >= total ? [] : exact.Skip((int)offset).Take(request.PageSize).ToList();

        var similar = new List<EvaluatedCar>();
        if (total < 6 && (request.MinYear.HasValue || request.MaxYear.HasValue ||
                          request.MinKm.HasValue || request.MaxKm.HasValue))
        {
            var exactIds = exact.Select(x => x.Entry.Car.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var candidate in evaluated)
            {
                if (exactIds.Contains(candidate.Entry.Car.Id) || filters.MatchesYearAndKm(candidate.Entry)) continue;
                var relaxed = filters.RelaxedMismatch(candidate.Entry);
                if (relaxed is null) continue;
                similar.Add(candidate with
                {
                    Mismatches = relaxed.Value.Messages,
                    YearDeviation = relaxed.Value.YearDeviation,
                    KmDeviation = relaxed.Value.KmDeviation
                });
            }
            similar = similar.OrderBy(x => (x.YearDeviation > 0 ? 1 : 0) + (x.KmDeviation > 0 ? 1 : 0))
                .ThenBy(x => x.YearDeviation).ThenBy(x => x.KmDeviation)
                .ThenByDescending(x => x.Keyword.Tier).ThenByDescending(x => x.Score)
                .ThenBy(x => x.Entry.Car.Id, StringComparer.Ordinal).Take(6).ToList();
        }

        var response = new CarSearchResponse(
            page.Select(ToResult).ToArray(), similar.Select(ToResult).ToArray(), total,
            safePage, request.PageSize, totalPages, request.Sort, city.Facets,
            snapshot.CreatedAtUtc, RankingVersion);
        logger.LogInformation("Car search completed in {DurationMs} ms using a {SnapshotAgeMs} ms snapshot; {Count} exact matches",
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            (clock.GetUtcNow().UtcDateTime - snapshot.CreatedAtUtc).TotalMilliseconds, total);
        return response;
    }

    public async Task<CarSuggestionsResponse> SuggestionsAsync(string query, string cityId, CancellationToken ct)
    {
        var normalized = SearchText.Normalize(query);
        if (normalized.Length < 2) return new([], clock.GetUtcNow().UtcDateTime);
        if (normalized.Length > 120 || SearchText.Tokens(normalized).Length > 8)
            throw new CarSearchValidationException("Search must be 120 characters or fewer and contain at most eight words.");
        var started = Stopwatch.GetTimestamp();
        var snapshot = await GetSnapshotAsync(ct);
        var tokens = SearchText.Tokens(normalized);
        var city = snapshot.Cities.GetValueOrDefault(cityId) ?? EmptyCity;
        var suggestions = city.Suggestions
            .Select(x => (Suggestion: x, Match: SearchText.Match(normalized, tokens, x.Normalized, x.Tokens)))
            .Where(x => x.Match.IsMatch)
            .OrderByDescending(x => x.Match.Tier)
            .ThenByDescending(x => x.Suggestion.Popularity)
            .ThenBy(x => x.Suggestion.Text.Length)
            .ThenBy(x => x.Suggestion.Text, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .Select(x => new CarSuggestion(x.Suggestion.Text, x.Suggestion.Type,
                x.Match.TierName)).ToArray();
        logger.LogInformation("Car suggestions completed in {DurationMs} ms using a {SnapshotAgeMs} ms snapshot; {Count} suggestions",
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            (clock.GetUtcNow().UtcDateTime - snapshot.CreatedAtUtc).TotalMilliseconds, suggestions.Length);
        return new(suggestions, snapshot.CreatedAtUtc);
    }

    public async Task RefreshIfDueAsync(CancellationToken ct)
    {
        try { await GetSnapshotAsync(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception error) { logger.LogError(error, "Search snapshot background refresh failed"); }
    }

    private async Task<SearchSnapshot> GetSnapshotAsync(CancellationToken ct)
    {
        var current = Volatile.Read(ref _snapshot);
        var now = clock.GetUtcNow().UtcDateTime;
        if (current is not null && Volatile.Read(ref _invalidated) == 0 &&
            now - current.CreatedAtUtc < RefreshInterval) return current;

        await _refreshLock.WaitAsync(ct);
        try
        {
            current = Volatile.Read(ref _snapshot);
            now = clock.GetUtcNow().UtcDateTime;
            if (current is not null && Volatile.Read(ref _invalidated) == 0 &&
                now - current.CreatedAtUtc < RefreshInterval) return current;
            try
            {
                var refreshed = await BuildSnapshotAsync(now, ct);
                Volatile.Write(ref _snapshot, refreshed);
                Interlocked.Exchange(ref _invalidated, 0);
                logger.LogInformation("Search snapshot refreshed with {ListingCount} listings", refreshed.ListingCount);
                return refreshed;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                if (current is null)
                {
                    logger.LogError(error, "Initial search snapshot load failed");
                    throw new SearchSnapshotUnavailableException("Search is temporarily unavailable. Please retry.", error);
                }
                logger.LogError(error, "Search snapshot refresh failed; retaining snapshot aged {SnapshotAge}",
                    now - current.CreatedAtUtc);
                return current;
            }
        }
        finally { _refreshLock.Release(); }
    }

    private async Task<SearchSnapshot> BuildSnapshotAsync(DateTime createdAtUtc, CancellationToken ct)
    {
        var carsTask = store.Cars.Find(x => !x.IsSold).ToListAsync(ct);
        var saversTask = store.SavedCars.Find(Builders<SavedCar>.Filter.Empty)
            .Project(x => new SaverProjection { CarId = x.CarId, UserId = x.UserId }).ToListAsync(ct);
        await Task.WhenAll(carsTask, saversTask);
        var saverGroups = saversTask.Result.GroupBy(x => x.CarId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.UserId).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var entries = carsTask.Result.Select(car =>
        {
            var published = car.PublishedAtUtc ?? ObjectIdTimestamp(car.Id);
            var text = SearchText.Normalize(string.Join(' ', car.Specs.Year.ToString(CultureInfo.InvariantCulture),
                car.Title, car.Brand, car.Model, car.Variant));
            var popularity = saverGroups.TryGetValue(car.Id ?? "", out var users)
                ? users.Count(user => !string.Equals(user, car.SellerId, StringComparison.Ordinal)) : 0;
            var classification = pricing.Classify(car);
            return new CarSearchEntry(car, text, SearchText.Tokens(text),
                SearchText.Normalize(car.Brand), SearchText.Normalize(car.Model),
                SearchText.Normalize(car.Specs.Fuel), SearchText.Normalize(car.Specs.Transmission),
                SearchText.Normalize(classification.BodyType), classification.BodyType, SearchText.Normalize(car.Specs.Owner),
                SearchText.Normalize(car.Location), SearchText.Normalize(car.Category), car.CityId ?? "",
                popularity, published);
        }).ToArray();
        var cities = entries.Where(entry => entry.CityId.Length > 0)
            .GroupBy(entry => entry.CityId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group =>
            {
                var cityCars = group.ToArray();
                return new CitySearchSnapshot(cityCars, BuildSuggestions(cityCars), BuildFacets(cityCars));
            }, StringComparer.OrdinalIgnoreCase);
        return new(cities, entries.Length, createdAtUtc);
    }

    private CarSearchItem ToResult(EvaluatedCar value)
    {
        var car = Clone(value.Entry.Car);
        car.Pricing = value.Price;
        try { car.Maintenance = maintenance.Estimate(car).Summary; }
        catch (Exception error) { logger.LogWarning(error, "Maintenance summary unavailable for searched car {CarId}", car.Id); }
        return new(car, Math.Round(value.Score, 6), value.Keyword.TierName, value.Mismatches);
    }

    private static IEnumerable<EvaluatedCar> Sort(IEnumerable<EvaluatedCar> source, string sort) => sort switch
    {
        "newest" => source.OrderByDescending(x => x.Entry.PublishedAtUtc).ThenBy(x => x.Entry.Car.Id, StringComparer.Ordinal),
        "price-asc" => source.OrderBy(x => x.Price.EffectivePrice).ThenBy(x => x.Entry.Car.Id, StringComparer.Ordinal),
        "price-desc" => source.OrderByDescending(x => x.Price.EffectivePrice).ThenBy(x => x.Entry.Car.Id, StringComparer.Ordinal),
        _ => source.OrderByDescending(x => x.Keyword.Tier).ThenByDescending(x => x.Score)
            .ThenBy(x => x.Entry.Car.Id, StringComparer.Ordinal)
    };

    private static double Score(KeywordMatch keyword, double filterAlignment, int popularity, DateTime publishedAtUtc, DateTime now)
    {
        var keywordQuality = keyword.Tier switch { 4 => 1d, 3 => .85d, 2 => .65d, 1 => .45d, _ => .5d };
        var popularityScore = Math.Log(1 + Math.Min(popularity, 100)) / Math.Log(101);
        var ageDays = Math.Max(0, (now - publishedAtUtc).TotalDays);
        var recency = 1d - Math.Min(ageDays, 730d) / 730d;
        return keywordQuality * .80d + filterAlignment * .10d + popularityScore * .07d + recency * .03d;
    }

    private static SuggestionEntry[] BuildSuggestions(CarSearchEntry[] entries)
    {
        var values = new Dictionary<string, SuggestionEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            Add("brand", entry.Car.Brand, entry.Popularity);
            Add("model", entry.Car.Model, entry.Popularity);
            Add("variant", entry.Car.Variant, entry.Popularity);
            Add("listing", entry.Car.Title, entry.Popularity);
        }
        return values.Values.ToArray();

        void Add(string type, string? value, int popularity)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var text = value.Trim();
            var normalized = SearchText.Normalize(text);
            var key = type + ":" + normalized;
            if (!values.TryGetValue(key, out var current) || popularity > current.Popularity)
            {
                values[key] = new(text, type, normalized, SearchText.Tokens(normalized), popularity);
            }
        }
    }

    private static CarSearchFacets BuildFacets(CarSearchEntry[] entries) => new(
        Values(entries.Select(x => x.Car.Brand)), Values(entries.Select(x => x.Car.Model)),
        Values(entries.Select(x => x.Car.Specs.Fuel)), Values(entries.Select(x => x.Car.Specs.Transmission)),
        Values(entries.Select(x => x.BodyTypeDisplay)), Values(entries.Select(x => x.Car.Specs.Owner)),
        Values(entries.Select(x => x.Car.Location)), Values(entries.Select(x => x.Car.Category)));

    private static string[] Values(IEnumerable<string?> values) => values.Where(x => !string.IsNullOrWhiteSpace(x))
        .Select(x => x!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();

    private static DateTime ObjectIdTimestamp(string? id) => ObjectId.TryParse(id, out var objectId)
        ? objectId.CreationTime.ToUniversalTime() : DateTime.UnixEpoch;

    private static Car Clone(Car source) => new()
    {
        Id = source.Id, Title = source.Title, Brand = source.Brand, Model = source.Model,
        Variant = source.Variant, Price = source.Price, Emi = source.Emi, Location = source.Location, CityId = source.CityId,
        Category = source.Category, BodyType = source.BodyType, IsOffRoad = source.IsOffRoad,
        PricingSettings = source.PricingSettings, PublishedAtUtc = source.PublishedAtUtc, Version = source.Version,
        Specs = new CarSpecs { Year = source.Specs.Year, Km = source.Specs.Km, Fuel = source.Specs.Fuel,
            Transmission = source.Specs.Transmission, Owner = source.Specs.Owner, Insurance = source.Specs.Insurance },
        Images = [.. source.Images], Features = [.. source.Features], Highlights = [.. source.Highlights]
    };

    private static readonly CitySearchSnapshot EmptyCity = new([], [], BuildFacets([]));
    private sealed record SearchSnapshot(IReadOnlyDictionary<string, CitySearchSnapshot> Cities,
        int ListingCount, DateTime CreatedAtUtc);
    private sealed record CitySearchSnapshot(CarSearchEntry[] Cars, SuggestionEntry[] Suggestions, CarSearchFacets Facets);
    private sealed record SuggestionEntry(string Text, string Type, string Normalized,
        string[] Tokens, int Popularity);
    private sealed record EvaluatedCar(CarSearchEntry Entry, RegionalPriceSummary Price,
        KeywordMatch Keyword, double Score, IReadOnlyList<string> Mismatches,
        int YearDeviation, int KmDeviation);
    private sealed class SaverProjection { public string CarId { get; set; } = ""; public string UserId { get; set; } = ""; }
}

internal sealed record CarSearchEntry(Car Car, string SearchText, string[] Tokens, string Brand,
    string Model, string Fuel, string Transmission, string BodyType, string BodyTypeDisplay,
    string Owner, string Location, string Category, string CityId, int Popularity, DateTime PublishedAtUtc);

public sealed class SearchSnapshotWorker(CarSearchService search, ILogger<SearchSnapshotWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await search.RefreshIfDueAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogError(error, "Search snapshot worker failed"); }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}

public sealed class CarSearchValidationException(string message) : Exception(message);
public sealed class SearchSnapshotUnavailableException(string message, Exception inner) : Exception(message, inner);

internal sealed class SearchFilters
{
    private readonly HashSet<string> _brands;
    private readonly HashSet<string> _models;
    private readonly HashSet<string> _fuels;
    private readonly HashSet<string> _transmissions;
    private readonly HashSet<string> _bodyTypes;
    private readonly HashSet<string> _owners;
    private readonly HashSet<string> _locations;
    private readonly HashSet<string> _categories;
    private readonly CarSearchRequest _request;

    private SearchFilters(CarSearchRequest request)
    {
        _request = request;
        _brands = Set(request.Brand); _models = Set(request.Model); _fuels = Set(request.Fuel);
        _transmissions = Set(request.Transmission); _bodyTypes = Set(request.BodyType);
        _owners = Set(request.Owner); _locations = Set(request.Location); _categories = Set(request.Category);
    }

    public static SearchFilters From(CarSearchRequest request) => new(request);

    public double Alignment(CarSearchEntry entry, long effectivePrice)
    {
        var sum = 0d;
        var count = 0;
        Add(effectivePrice, _request.MinPrice, _request.MaxPrice, false, 500_000);
        Add(entry.Car.Specs.Year, _request.MinYear, _request.MaxYear, true, 10);
        Add(entry.Car.Specs.Km, _request.MinKm, _request.MaxKm, false, 50_000);
        return count == 0 ? 1d : sum / count;

        void Add(long value, long? min, long? max, bool preferHigher, long openRangeSpan)
        {
            if (min is null && max is null) return;
            count++;
            // Explicit limits stay hard filters. This only orders eligible alternatives.
            var floor = min ?? Math.Max(0, max!.Value - openRangeSpan);
            var ceiling = max ?? floor + openRangeSpan;
            if (value < (min ?? long.MinValue) || value > (max ?? long.MaxValue)) return;
            var fraction = Math.Clamp((value - floor) / (double)Math.Max(1, ceiling - floor), 0d, 1d);
            sum += min == max ? 1d : preferHigher ? fraction : 1d - fraction;
        }
    }

    public bool MatchesStrictAttributes(CarSearchEntry entry) =>
        Matches(_brands, entry.Brand) && Matches(_models, entry.Model) &&
        Matches(_fuels, entry.Fuel) && Matches(_transmissions, entry.Transmission) &&
        Matches(_bodyTypes, entry.BodyType) && Matches(_owners, entry.Owner) &&
        Matches(_locations, entry.Location) && Matches(_categories, entry.Category);

    public bool MatchesPrice(long price) => (!_request.MinPrice.HasValue || price >= _request.MinPrice) &&
        (!_request.MaxPrice.HasValue || price <= _request.MaxPrice);

    public bool MatchesYearAndKm(CarSearchEntry entry) => InRange(entry.Car.Specs.Year, _request.MinYear, _request.MaxYear) &&
        InRange(entry.Car.Specs.Km, _request.MinKm, _request.MaxKm);

    public (IReadOnlyList<string> Messages, int YearDeviation, int KmDeviation)? RelaxedMismatch(CarSearchEntry entry)
    {
        var year = entry.Car.Specs.Year;
        var km = entry.Car.Specs.Km;
        var yearDeviation = Deviation(year, _request.MinYear, _request.MaxYear);
        var kmDeviation = Deviation(km, _request.MinKm, _request.MaxKm);
        if (yearDeviation > 2 || kmDeviation > 20_000 || yearDeviation == 0 && kmDeviation == 0) return null;
        var messages = new List<string>();
        if (yearDeviation > 0) messages.Add($"Year is {yearDeviation} {(yearDeviation == 1 ? "year" : "years")} outside your range");
        if (kmDeviation > 0) messages.Add($"Distance is {kmDeviation:N0} km outside your range");
        return (messages, yearDeviation, kmDeviation);
    }

    private static HashSet<string> Set(IEnumerable<string> values) => values.Where(x => !string.IsNullOrWhiteSpace(x))
        .Select(SearchText.Normalize).ToHashSet(StringComparer.Ordinal);
    private static bool Matches(HashSet<string> filter, string value) => filter.Count == 0 || filter.Contains(value);
    private static bool InRange(int value, int? minimum, int? maximum) =>
        (!minimum.HasValue || value >= minimum) && (!maximum.HasValue || value <= maximum);
    private static int Deviation(int value, int? minimum, int? maximum) => minimum.HasValue && value < minimum ? minimum.Value - value :
        maximum.HasValue && value > maximum ? value - maximum.Value : 0;
}

internal readonly record struct KeywordMatch(bool IsMatch, int Tier)
{
    public string TierName => Tier switch { 4 => "exact phrase", 3 => "exact keywords", 2 => "prefix", 1 => "fuzzy", _ => "all listings" };
}

internal static class SearchText
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        var spacing = false;
        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(character))
            {
                if (spacing && builder.Length > 0) builder.Append(' ');
                builder.Append(char.ToLowerInvariant(character));
                spacing = false;
            }
            else spacing = true;
        }
        return builder.ToString().Replace("maruti suzuki", "maruti", StringComparison.Ordinal);
    }

    public static string[] Tokens(string normalized) => normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public static KeywordMatch Match(string query, string[] queryTokens, string text, string[] textTokens)
    {
        if (queryTokens.Length == 0) return new(true, 0);
        if (ContainsPhrase(queryTokens, textTokens)) return new(true, 4);
        if (queryTokens.All(q => textTokens.Contains(q, StringComparer.Ordinal))) return new(true, 3);
        if (queryTokens.All(q => textTokens.Any(t => t.StartsWith(q, StringComparison.Ordinal)))) return new(true, 2);
        if (queryTokens.All(q => textTokens.Any(t => IsFuzzyMatch(q, t)))) return new(true, 1);
        return new(false, 0);
    }

    private static bool ContainsPhrase(string[] queryTokens, string[] textTokens)
    {
        if (queryTokens.Length > textTokens.Length) return false;
        for (var start = 0; start <= textTokens.Length - queryTokens.Length; start++)
            if (queryTokens.Select((token, offset) => token == textTokens[start + offset]).All(x => x)) return true;
        return false;
    }

    private static bool IsFuzzyMatch(string query, string candidate)
    {
        if (query.All(char.IsDigit) || query.Length <= 3) return candidate.StartsWith(query, StringComparison.Ordinal);
        var allowance = query.Length <= 7 ? 1 : 2;
        if (Math.Abs(query.Length - candidate.Length) > allowance) return false;
        return DistanceAtMost(query, candidate, allowance);
    }

    private static bool DistanceAtMost(string left, string right, int maximum)
    {
        var matrix = new int[left.Length + 1, right.Length + 1];
        for (var i = 0; i <= left.Length; i++) matrix[i, 0] = i;
        for (var j = 0; j <= right.Length; j++) matrix[0, j] = j;
        for (var i = 1; i <= left.Length; i++)
        {
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                matrix[i, j] = Math.Min(Math.Min(matrix[i, j - 1] + 1, matrix[i - 1, j] + 1), matrix[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && left[i - 1] == right[j - 2] && left[i - 2] == right[j - 1])
                    matrix[i, j] = Math.Min(matrix[i, j], matrix[i - 2, j - 2] + 1);
            }
        }
        return matrix[left.Length, right.Length] <= maximum;
    }
}

