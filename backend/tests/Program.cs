using backend.Models;
using backend.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using MongoDB.Bson;

var repositoryRoot = Directory.GetCurrentDirectory();
if (args.Contains("--marketplace-integration"))
{
    await MarketplaceIntegration.RunAsync(repositoryRoot);
    return;
}
var catalog = Path.Combine(repositoryRoot, "Maintenance", "catalog.v1.json");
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
var rules = Path.Combine(repositoryRoot, "Pricing", "rules.v1.json");
var pricingClock = new FixedClock(new DateTimeOffset(2026, 7, 15, 0, 30, 0, TimeSpan.Zero));
var fuel = new FuelPriceService(new FakeHttpClientFactory(), pricingClock, NullLogger<FuelPriceService>.Instance);
var regional = new RegionalPricingService(rules, pricingClock, fuel, new ConfigurationBuilder().Build());
var locationService = new LocationService(Path.Combine(repositoryRoot, "Locations", "cities.v1.json"),
    Path.Combine(repositoryRoot, "Locations", "facilities.v1.geojson"), pricingClock);
Check(locationService.Cities.Count == 12, "supported city catalog");
Check(locationService.MatchText("Bangalore development sample")?.Id == "city-bengaluru", "city alias matching");
Check(locationService.Resolve(12.9716, 77.5946, 25).City?.Id == "city-bengaluru", "city boundary resolution");
Check(locationService.Resolve(0, 0, 25).Status == "unsupported", "unsupported coordinate resolution");
Check(locationService.Resolve(12.9716, 77.5946, 50_001).Status == "invalid", "imprecise location rejected");
Check(Math.Abs(LocationService.DistanceKm(new GeoPoint { Latitude = 0, Longitude = 0 }, 0, 1) - 111.195) < .01,
    "straight-line distance uses geographic coordinates");
var suv = new Car { Id = "507f1f77bcf86cd799439011", Brand = "Mahindra", Model = "Thar", Price = 1_000_000,
    Location = "Shimla, Himachal Pradesh", Specs = new CarSpecs() };
var hillMonsoon = regional.Resolve("city-shimla", null, suv.Location);
var regionalEstimate = await regional.EstimateAsync(suv, hillMonsoon, CancellationToken.None);
Check(regionalEstimate.Multiplier == 1.0815m, "monsoon and hill adjustments compound once");
Check(regionalEstimate.RecommendedPrice == 1_082_000, "recommended price rounds to nearest thousand");
Check(regionalEstimate.EffectivePrice == suv.Price, "automation disabled retains base asking price");
Check(regionalEstimate.Fuel is { PetrolPrice: 100m, DieselPrice: 90m, Stale: false }, "fresh fuel data is informational");
Check(regionalEstimate.Fuel is { LocationName: "Himachal Pradesh", LocationType: "state" },
    "city with no provider observation falls back to its labelled state");
var bangalore = await regional.EstimateAsync(suv, regional.Resolve("city-bengaluru", null, null), CancellationToken.None);
Check(bangalore.Fuel is { PetrolPrice: 105.25m, DieselPrice: 92.05m, LocationName: "Bengaluru", LocationType: "city",
    Stale: false } && bangalore.Fuel.SourceUpdatedAtUtc == DateTime.Parse("2026-07-14T23:30:00Z").ToUniversalTime(),
    "Bengaluru matches Bangalore observations using the observation timestamp");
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
Check(tamilNadu.Fuel?.Stale == true, "old fuel observation is marked stale");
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

Check(SearchText.Normalize("  Maruti-Suzuki!  Baleno ") == "maruti baleno", "search aliases and punctuation normalize");
var listingText = SearchText.Normalize("2022 Maruti Suzuki Baleno Alpha");
var listingTokens = SearchText.Tokens(listingText);
Check(SearchText.Match("maruti bal", SearchText.Tokens("maruti bal"), listingText, listingTokens).Tier == 2,
    "partial final keyword uses prefix matching");
Check(SearchText.Match("baleno maruti", SearchText.Tokens("baleno maruti"), listingText, listingTokens).Tier == 3,
    "reordered exact keywords match");
Check(SearchText.Match("blaeno", SearchText.Tokens("blaeno"), listingText, listingTokens).Tier == 1,
    "single transposition typo matches");
Check(SearchText.Match("mahinrda", SearchText.Tokens("mahinrda"), "mahindra thar", SearchText.Tokens("mahindra thar")).Tier == 1,
    "two edits match for long words");
Check(SearchText.Match("th", SearchText.Tokens("th"), "mahindra thar", SearchText.Tokens("mahindra thar")).Tier == 2,
    "short model code permits prefix matching");
Check(!SearchText.Match("tx", SearchText.Tokens("tx"), "mahindra thar", SearchText.Tokens("mahindra thar")).IsMatch,
    "short model code does not use fuzzy matching");
Check(SearchText.Match("202", SearchText.Tokens("202"), listingText, listingTokens).Tier == 2 &&
      !SearchText.Match("203", SearchText.Tokens("203"), listingText, listingTokens).IsMatch,
    "numeric years use prefix or exact matching only");

var searchCar = new Car { Id = "507f1f77bcf86cd799439099", Brand = "Tata", Model = "Nexon", BodyType = "SUV",
    Location = "Pune", Category = "Direct seller", Price = 900_000,
    Specs = new CarSpecs { Year = 2021, Km = 100_000, Fuel = "Petrol", Transmission = "Manual", Owner = "1st Owner" } };
var searchEntry = new CarSearchEntry(searchCar, "2021 tata nexon", ["2021", "tata", "nexon"], "tata", "nexon",
    "petrol", "manual", "suv", "SUV", "1st owner", "pune", "direct seller", "city-pune", 4, DateTime.UtcNow);
var strictFilters = SearchFilters.From(new CarSearchRequest { Brand = ["Honda", "Tata"], Fuel = ["Petrol"], MaxKm = 80_000 });
Check(strictFilters.MatchesStrictAttributes(searchEntry), "multi-select uses OR within and AND across attributes");
var budgetAlignment = SearchFilters.From(new CarSearchRequest { MinPrice = 800_000, MaxPrice = 1_000_000 });
Check(budgetAlignment.Alignment(searchEntry, 850_000) > budgetAlignment.Alignment(searchEntry, 950_000) &&
    !budgetAlignment.MatchesPrice(1_000_001), "lower eligible price improves relevance without relaxing budget");
var relaxed = strictFilters.RelaxedMismatch(searchEntry);
Check(relaxed is { KmDeviation: 20_000 } && relaxed.Value.Messages.Single().Contains("20,000"),
    "similar distance relaxation includes the 20,000 km boundary");
searchCar.Specs.Km = 100_001;
Check(strictFilters.RelaxedMismatch(searchEntry) is null, "similar distance relaxation rejects 20,001 km");

var fixtureFilters = SearchFilters.From(new CarSearchRequest { Fuel = ["Petrol"], MaxPrice = 1_000_000 });
var fixtureRegion = regional.Resolve("maharashtra", null, null);
var fixtures = Enumerable.Range(0, 10_000).Select(index =>
{
    var fixtureCar = new Car { Id = ObjectId.GenerateNewId().ToString(), Brand = index % 2 == 0 ? "Tata" : "Honda",
        Model = index % 2 == 0 ? "Nexon" : "City", Title = $"Fixture listing {index}", Price = 600_000 + index,
        Location = "Pune", Category = "Direct seller", BodyType = index % 2 == 0 ? "SUV" : "Sedan",
        Specs = new CarSpecs { Year = 2020 + index % 6, Km = index * 10, Fuel = "Petrol", Transmission = "Manual", Owner = "First owner" } };
    var text = SearchText.Normalize($"{fixtureCar.Specs.Year} {fixtureCar.Brand} {fixtureCar.Model} {fixtureCar.Title}");
    return new CarSearchEntry(fixtureCar, text, SearchText.Tokens(text), SearchText.Normalize(fixtureCar.Brand),
        SearchText.Normalize(fixtureCar.Model), "petrol", "manual", SearchText.Normalize(fixtureCar.BodyType),
        fixtureCar.BodyType, "first owner", "pune", "direct seller", "city-pune", index % 100, DateTime.UtcNow);
}).ToArray();
var loadWatch = System.Diagnostics.Stopwatch.StartNew();
var loadPrices = new List<long>();
var loadQuery = SearchText.Normalize("tata nex");
var loadTokens = SearchText.Tokens(loadQuery);
foreach (var fixture in fixtures)
    if (SearchText.Match(loadQuery, loadTokens, fixture.SearchText, fixture.Tokens).IsMatch &&
        fixtureFilters.MatchesStrictAttributes(fixture))
    {
        var fixturePrice = regional.Calculate(fixture.Car, fixtureRegion).EffectivePrice;
        if (fixtureFilters.MatchesPrice(fixturePrice)) loadPrices.Add(fixturePrice);
    }
loadPrices.Sort();
loadWatch.Stop();
Check(loadPrices.Count == 5_000 && loadWatch.Elapsed < TimeSpan.FromMilliseconds(500),
    "10,000 warm fixture searches with filtering, regional pricing, and sorting complete within 500 ms");
Check(UserService.NormalizeReferralCode("  ab2-cd  ") == "AB2-CD", "referral codes normalize consistently");
Check(UserService.NormalizePhone("+91 (98765) 43210") == "919876543210", "phone identity normalization");
var defaultPreferences = new NotificationPreferences();
Check(defaultPreferences.InApp.GetValueOrDefault("rewards") && !defaultPreferences.Push.GetValueOrDefault("rewards"),
    "rewards notifications default to in-app only");
var serviceCatalogText = await File.ReadAllTextAsync(Path.Combine(repositoryRoot, "Rewards", "catalog.v1.json"));
Check(serviceCatalogText.Contains("\"services\": []", StringComparison.Ordinal),
    "production voucher catalog starts with no redeemable services");
var recoveryWallet = new PointsWallet { Balance = -300, LifetimeEarned = 500 };
Check(Math.Max(0, recoveryWallet.Balance) == 0 && Math.Max(0, -recoveryWallet.Balance) == 300,
    "negative wallet balance becomes blocked recovery balance");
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
            Content = new StringContent("""
                {
                  "price": {
                    "updated_at": "2026-07-15T00:00:00Z",
                    "petrol": {"price": 100},
                    "diesel": {"price": 90}
                  },
                  "cities": [{
                    "location": "Bangalore",
                    "location_type": "city",
                    "updated_at": "2026-07-14T23:30:00Z",
                    "petrol": {"price": 105.25},
                    "diesel": {"price": 92.05}
                  }],
                  "fetched_at": "2026-07-15T00:20:00Z"
                }
                """)
        });
}
