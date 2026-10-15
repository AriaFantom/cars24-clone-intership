using backend.Models;
using backend.Services;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.DataProtection;

var catalog = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Maintenance/catalog.v1.json"));
var clock = new FixedClock(new DateTimeOffset(2026, 9, 25, 0, 0, 0, TimeSpan.Zero));
var service = new MaintenanceEstimateService(catalog, clock);
var checkedCount = 0;

Car Car(int year, int km, string brand = "Renault", string model = "Kwid") =>
    new() { Brand = brand, Model = model, Specs = new CarSpecs { Year = year, Km = km } };
void Check(bool condition, string name)
{
    checkedCount++;
    if (!condition) throw new Exception($"Failed: {name}");
}

foreach (var (age, factor) in new[] { (0, 1m), (2, 1m), (3, 1.15m), (5, 1.15m), (6, 1.30m), (9, 1.30m), (10, 1.50m) })
    Check(service.Estimate(Car(2026 - age, 0)).AgeMultiplier == factor, $"age {age}");
foreach (var (km, factor) in new[] { (0, 1m), (40000, 1m), (40001, 1.15m), (80000, 1.15m), (80001, 1.30m), (120000, 1.30m), (120001, 1.50m) })
    Check(service.Estimate(Car(2024, km)).MileageMultiplier == factor, $"km {km}");
Check(service.Estimate(Car(2020, 80000)).Summary.Level == "Moderate Maintenance Expected", "6 years at 80,000 km");
Check(service.Estimate(Car(2020, 80001)).Summary.Level == "High Maintenance Expected", "6 years at 80,001 km");
Check(service.Estimate(Car(2024, 40000)).Summary.Level == "Lower Maintenance Expected", "lower threshold");
Check(service.Estimate(Car(2024, 40001)).Summary.Level == "Moderate Maintenance Expected", "moderate threshold");
Check(service.Estimate(Car(2020, 80001, " hyundai ", "I-20 Active")).Summary.Basis == "Model-level", "normalized model matching");
foreach (var (brand, model) in new[] { ("Renault", "Kwid"), ("Hyundai", "i20 Active"), ("Tata", "Nexon"), ("Maruti Suzuki", "Baleno"), ("Mahindra", "Thar"), ("Honda", "City") })
    Check(service.Estimate(Car(2021, 30000, brand, model)).Summary.Basis == "Model-level", $"model {brand} {model}");
Check(service.Estimate(Car(2020, 80001, "Hyundai", "Unknown")).Summary.Basis == "Brand-level sample", "brand fallback");
Check(service.Estimate(Car(2020, 80001, "Unknown", "Unknown")).Summary.Status == "unavailable", "unknown brand");
Check(service.Estimate(Car(2027, 1000)).Summary.Status == "unavailable", "future model year");
Check(service.Estimate(Car(1885, 1000)).Summary.Status == "unavailable", "impossible model year");
var estimate = service.Estimate(Car(2022, 96000));
Check(estimate.AnnualService + estimate.AnnualWearAndRepairReserve == estimate.AnnualTotal, "annual split");
Check(estimate.Summary.MonthlyEstimate == (int)Math.Round(estimate.AnnualTotal!.Value / 12m, 0, MidpointRounding.AwayFromZero), "monthly total");
Check(estimate.Insights[0].Text.Contains("4,000 km"), "service milestone");
Check(estimate.Insights.All(i => !i.Text.Contains("likely to need replacement", StringComparison.OrdinalIgnoreCase)), "no definitive wear claim");
Check(estimate.Insights.All(i => i.Text.Contains("records") || i.Text.Contains("inspection")), "history warning");
var missingCatalog = new MaintenanceEstimateService(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json"), clock);
Check(missingCatalog.Estimate(Car(2020, 80001)).Summary.Status == "unavailable", "missing catalog does not block listings");
var quiet = new NotificationPreferences
{
    QuietHoursEnabled = true, QuietStart = "22:00", QuietEnd = "08:00", TimeZone = "Asia/Kolkata"
};
Check(QuietHours.NextAllowedUtc(new DateTime(2026, 10, 6, 17, 0, 0, DateTimeKind.Utc), quiet)
    == new DateTime(2026, 10, 7, 2, 30, 0, DateTimeKind.Utc), "overnight quiet hours");
Check(QuietHours.NextAllowedUtc(new DateTime(2026, 10, 6, 4, 0, 0, DateTimeKind.Utc), quiet)
    == new DateTime(2026, 10, 6, 4, 0, 0, DateTimeKind.Utc), "outside quiet hours");
quiet.TimeZone = "America/New_York";
quiet.QuietStart = "22:00";
quiet.QuietEnd = "01:30";
Check(QuietHours.NextAllowedUtc(new DateTime(2026, 11, 1, 4, 30, 0, DateTimeKind.Utc), quiet)
    == new DateTime(2026, 11, 1, 6, 30, 0, DateTimeKind.Utc), "daylight-saving overlap");
Check(AttachmentScanner.Mime(Encoding.ASCII.GetBytes("%PDF-1.7\n/Encrypt")) is null, "encrypted PDF rejected");
Check(AttachmentScanner.Mime(Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj")) == "application/pdf", "PDF signature");
Check(AttachmentScanner.Mime(Encoding.ASCII.GetBytes("fake.jpg")) is null, "spoofed image rejected");

var rules = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Pricing/rules.v1.json"));
var pricingClock = new FixedClock(new DateTimeOffset(2026, 7, 15, 0, 30, 0, TimeSpan.Zero));
var fuel = new FuelPriceService(new FakeHttpClientFactory(), pricingClock, NullLogger<FuelPriceService>.Instance);
var regional = new RegionalPricingService(rules, pricingClock, fuel, new ConfigurationBuilder().Build());
var suv = new Car { Id = "507f1f77bcf86cd799439011", Brand = "Mahindra", Model = "Thar", Price = 1_000_000,
    Location = "Shimla, Himachal Pradesh", Specs = new CarSpecs() };
var hillMonsoon = regional.Resolve("city-shimla", null, suv.Location);
var regionalEstimate = await regional.EstimateAsync(suv, hillMonsoon, CancellationToken.None);
Check(regionalEstimate.Multiplier == 1.0815m, "monsoon and hill adjustments compound once");
Check(regionalEstimate.RecommendedPrice == 1_082_000, "recommended price rounds to nearest thousand");
Check(regionalEstimate.EffectivePrice == suv.Price, "automation disabled retains base asking price");
var noRegion = await regional.EstimateAsync(suv, regional.Resolve(null, null, "Unknown place"), CancellationToken.None);
Check(noRegion.RecommendedPrice == suv.Price && noRegion.Adjustments.Count == 0,
    "missing region falls back to the unadjusted base price");
suv.PricingSettings = new AutomaticPricingSettings { Enabled = true, MinimumPrice = 900_000, MaximumPrice = 1_050_000 };
regionalEstimate = await regional.EstimateAsync(suv, hillMonsoon, CancellationToken.None);
Check(regionalEstimate.RecommendedPrice == 1_082_000 && regionalEstimate.EffectivePrice == 1_050_000 && regionalEstimate.ConstrainedBySellerLimits,
    "seller maximum constrains automated price without hiding recommendation");
var hatchback = new Car { Brand = "Renault", Model = "Kwid", Price = 500_000, Location = "Mumbai", Specs = new CarSpecs() };
var neutral = await regional.EstimateAsync(hatchback, regional.Resolve("maharashtra", null, hatchback.Location), CancellationToken.None);
Check(neutral.RecommendedPrice == hatchback.Price && neutral.Adjustments.Count == 0, "hatchback remains neutral");
Check(regional.Regions.Count(x => !x.IsCity) == 36 && regional.Regions.Count == 49 &&
    regional.IsValidRegion("ladakh") && regional.IsValidRegion("city-gangtok"),
    "all states and union territories plus city overrides are exposed");
var octoberClock = new FixedClock(new DateTimeOffset(2026, 10, 1, 0, 30, 0, TimeSpan.Zero));
var octoberPricing = new RegionalPricingService(rules, octoberClock,
    new FuelPriceService(new FakeHttpClientFactory(), octoberClock, NullLogger<FuelPriceService>.Instance),
    new ConfigurationBuilder().Build());
var octoberSuv = new Car { Brand = "Tata", Model = "Nexon", Price = 1_000_000, Specs = new CarSpecs() };
var tamilNadu = await octoberPricing.EstimateAsync(octoberSuv,
    octoberPricing.Resolve("tamil-nadu", null, null), CancellationToken.None);
var ladakh = await regional.EstimateAsync(octoberSuv,
    regional.Resolve("ladakh", null, null), CancellationToken.None);
Check(tamilNadu.RecommendedPrice == 1_030_000, "Tamil Nadu monsoon starts in October");
Check(ladakh.RecommendedPrice == 1_000_000, "Ladakh has no monsoon uplift");
var hillOnly = await octoberPricing.EstimateAsync(octoberSuv,
    octoberPricing.Resolve("city-shimla", null, null), CancellationToken.None);
Check(hillOnly.RecommendedPrice == 1_050_000, "hill uplift applies outside the configured monsoon");
var quoteClock = new MutableClock(new DateTimeOffset(2026, 7, 15, 0, 30, 0, TimeSpan.Zero));
var quoteRegional = new RegionalPricingService(rules, quoteClock,
    new FuelPriceService(new FakeHttpClientFactory(), quoteClock, NullLogger<FuelPriceService>.Instance),
    new ConfigurationBuilder().Build());
var quoteCar = new Car { Id = "507f1f77bcf86cd799439012", Brand = "Tata", Model = "Nexon",
    Price = 800_000, Version = 4, Specs = new CarSpecs() };
var quoteEstimate = await quoteRegional.EstimateAsync(quoteCar,
    quoteRegional.Resolve("maharashtra", null, null), CancellationToken.None);
var quoteService = new PricingQuoteService(new EphemeralDataProtectionProvider(), quoteClock, quoteRegional);
var issuedQuote = quoteService.Create(quoteCar, "buyer", quoteEstimate);
Check(quoteService.Validate(issuedQuote.Token, quoteCar, "buyer").EffectivePrice == quoteEstimate.EffectivePrice,
    "signed quote preserves the effective price snapshot");
quoteCar.Version++;
CheckThrows(() => quoteService.Validate(issuedQuote.Token, quoteCar, "buyer"), "seller edit invalidates quote");
quoteCar.Version--;
quoteClock.Advance(TimeSpan.FromHours(25));
CheckThrows(() => quoteService.Validate(issuedQuote.Token, quoteCar, "buyer"), "quote expires after 24 hours");
Console.WriteLine($"Passed {checkedCount} calculation, timing, and file checks.");

void CheckThrows(Action action, string name)
{
    try { action(); }
    catch (InvalidOperationException) { Check(true, name); return; }
    Check(false, name);
}

sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

sealed class MutableClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan amount) => _now += amount;
}

sealed class FakeHttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new FakeHandler()) { BaseAddress = new Uri("https://example.test/") };
}
sealed class FakeHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{\"price\":{\"petrol\":{\"price\":100},\"diesel\":{\"price\":90}},\"fetched_at\":\"2026-07-15T00:00:00Z\"}")
        });
}
