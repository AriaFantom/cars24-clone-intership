using backend.Models;
using backend.Services;
using System.Text;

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
Console.WriteLine($"Passed {checkedCount} calculation, timing, and file checks.");

sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
