using System.Text.Json;
using System.Text.RegularExpressions;
using backend.Models;

namespace backend.Services;

public sealed record MaintenanceSource(string Title, string Url);
public sealed record MaintenanceSummary(string Status, string Level, int? MonthlyEstimate, string? Basis);
public sealed record MaintenanceInsight(string Text);
public sealed record MaintenanceEstimate(
    MaintenanceSummary Summary,
    int? MonthlyLow,
    int? MonthlyHigh,
    int? AnnualTotal,
    int? AnnualService,
    int? AnnualWearAndRepairReserve,
    int AgeYears,
    int Kilometres,
    decimal AgeMultiplier,
    decimal MileageMultiplier,
    string[] Reasons,
    MaintenanceInsight[] Insights,
    MaintenanceSource[] Sources,
    string? ResearchedAt,
    string CatalogVersion,
    string Methodology);

public sealed class MaintenanceEstimateService
{
    private readonly Catalog _catalog;
    private readonly TimeProvider _clock;

    public MaintenanceEstimateService(IHostEnvironment environment, TimeProvider clock)
        : this(Path.Combine(environment.ContentRootPath, "Maintenance", "catalog.v1.json"), clock) { }

    public MaintenanceEstimateService(string catalogPath, TimeProvider clock)
    {
        try
        {
            _catalog = JsonSerializer.Deserialize<Catalog>(File.ReadAllText(catalogPath),
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? new Catalog();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _catalog = new Catalog();
        }
        _clock = clock;
    }

    public MaintenanceEstimate Estimate(Car car)
    {
        var year = _clock.GetUtcNow().Year;
        var vehicleYear = car.Specs?.Year ?? 0;
        var km = car.Specs?.Km ?? -1;
        var valid = vehicleYear >= 1886 && vehicleYear <= year && km >= 0;
        var age = valid ? year - vehicleYear : 0;
        var level = valid
            ? age >= 6 && km > 80000 ? "High Maintenance Expected"
              : age >= 3 || km > 40000 ? "Moderate Maintenance Expected"
              : "Lower Maintenance Expected"
            : "Estimate unavailable";
        var reasons = valid
            ? new[]
            {
                $"Approximate age: {age} years, based on model year {vehicleYear}.",
                $"Odometer: {km:N0} km.",
                age >= 6 && km > 80000
                    ? "Both the 6-year and 80,000-km high-maintenance thresholds are exceeded."
                    : age >= 3 || km > 40000
                        ? "Age or kilometres place this car in a moderate maintenance band."
                        : "Age and kilometres are in the lower maintenance bands."
            }
            : ["The listing year or odometer is invalid; an estimate cannot be calculated."];
        var model = _catalog.Models.FirstOrDefault(x =>
            Normalize(x.Brand) == Normalize(car.Brand) && Normalize(x.Model) == Normalize(car.Model));
        var cost = model ?? _catalog.BrandFallbacks.FirstOrDefault(x =>
            Normalize(x.Brand) == Normalize(car.Brand));
        var basis = model is not null ? "Model-level" : cost is not null ? "Brand-level sample" : null;
        var ageFactor = valid ? BandMultiplier(_catalog.AgeBands, age) : 1m;
        var mileageFactor = valid ? BandMultiplier(_catalog.MileageBands, km) : 1m;
        var insights = valid ? BuildInsights(km, model?.ServiceIntervalKm).ToArray() : [];
        var methodology = $"Approximate budget in INR, using {(valid ? age.ToString() : "unknown")} years from model year and {_catalog.AssumedAnnualKm:N0} km/year for annualising published service and wear costs. " +
            "The repair and wear reserve is a planning assumption, not a quoted repair bill. " +
            "Service history and condition are unknown; confirm previous work and obtain an inspection. " +
            "Excludes fuel, insurance, financing, depreciation and accident repairs.";
        if (!valid || cost is null)
            return new(
                new("unavailable", level, null, basis), null, null, null, null, null,
                age, Math.Max(km, 0), ageFactor, mileageFactor, reasons, insights,
                cost?.Sources ?? [], cost is null ? null : _catalog.ResearchedAt,
                _catalog.Version, cost is null
                    ? "No researched model or brand cost sample is available. " + methodology
                    : methodology);

        var factor = ageFactor * mileageFactor;
        var annualService = Round((cost.ServiceMin + cost.ServiceMax) / 2m * factor);
        var annualTotal = Round(((cost.ServiceMin + cost.ServiceMax + cost.ReserveMin + cost.ReserveMax) / 2m) * factor);
        var annualReserve = annualTotal - annualService;
        var low = Round((cost.ServiceMin + cost.ReserveMin) * factor / 12m);
        var high = Round((cost.ServiceMax + cost.ReserveMax) * factor / 12m);
        return new(
            new("available", level, Round(annualTotal / 12m), basis),
            low, high, annualTotal, annualService, annualReserve,
            age, km, ageFactor, mileageFactor, reasons, insights, cost.Sources,
            _catalog.ResearchedAt, _catalog.Version, methodology);
    }

    private static IEnumerable<MaintenanceInsight> BuildInsights(int km, int? interval)
    {
        if (interval is > 0)
        {
            var remaining = interval.Value - km % interval.Value;
            yield return new($"Next scheduled service mileage milestone in {remaining:N0} km. Check records: an earlier service may have been missed or completed.");
        }
        yield return new("Ask for brake-pad inspection and replacement records; wear depends on driving and prior servicing.");
        yield return new("Ask for tyre tread, age and condition inspection; confirm any previous tyre replacement.");
    }

    private static decimal BandMultiplier(Band[] bands, int value) =>
        bands.Where(x => value >= x.Min).OrderByDescending(x => x.Min).FirstOrDefault()?.Multiplier ?? 1m;
    private static int Round(decimal amount) => (int)Math.Round(amount, 0, MidpointRounding.AwayFromZero);
    private static string Normalize(string? value) =>
        Regex.Replace(value ?? "", "[^a-z0-9]", "", RegexOptions.IgnoreCase).ToLowerInvariant();

    private sealed class Catalog
    {
        public string Version { get; set; } = "";
        public string ResearchedAt { get; set; } = "";
        public int AssumedAnnualKm { get; set; }
        public Band[] AgeBands { get; set; } = [];
        public Band[] MileageBands { get; set; } = [];
        public CostEntry[] Models { get; set; } = [];
        public CostEntry[] BrandFallbacks { get; set; } = [];
    }
    private sealed class Band
    {
        public int Min { get; set; }
        public decimal Multiplier { get; set; }
    }
    private sealed class CostEntry
    {
        public string Brand { get; set; } = "";
        public string Model { get; set; } = "";
        public decimal ServiceMin { get; set; }
        public decimal ServiceMax { get; set; }
        public decimal ReserveMin { get; set; }
        public decimal ReserveMax { get; set; }
        public int? ServiceIntervalKm { get; set; }
        public MaintenanceSource[] Sources { get; set; } = [];
    }
}
