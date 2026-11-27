using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using backend.Controllers;
using backend.Models;
using MongoDB.Driver;

namespace backend.Services;

public sealed class SavedPriceService(MarketplaceStore store, RegionalPricingService pricing)
{
    public async Task RefreshCarAsync(Car car, bool notify, CancellationToken ct)
    {
        var savedRows = await store.SavedCars.Find(x => x.CarId == car.Id).ToListAsync(ct);
        foreach (var saved in savedRows)
        {
            var region = pricing.ResolveSaved(saved.PricingRegionId, car.Location);
            var result = await pricing.EstimateAsync(car, region, ct);
            var update = Builders<SavedCar>.Update
                .Set(x => x.PricingRegionId, result.RegionId)
                .Set(x => x.LastEffectivePrice, result.EffectivePrice)
                .Set(x => x.LastRulesVersion, result.RulesVersion);
            if (notify && saved.LastEffectivePrice is { } previous && result.EffectivePrice < previous)
                update = update.Push(x => x.PendingNotices, MarketplaceController.Notice(saved.UserId,
                    "priceDrop", "A saved car has a lower regional price", "/buy-car#car-" + car.Id,
                    "car:" + car.Id + ":region:" + (result.RegionId ?? "none")));
            var filter = Builders<SavedCar>.Filter.Eq(x => x.Id, saved.Id) &
                (saved.LastEffectivePrice is null
                    ? Builders<SavedCar>.Filter.Eq(x => x.LastEffectivePrice, null)
                    : Builders<SavedCar>.Filter.Eq(x => x.LastEffectivePrice, saved.LastEffectivePrice));
            await store.SavedCars.UpdateOneAsync(filter, update, cancellationToken: ct);
        }
    }
}

public sealed class RegionalPriceRefreshWorker(MarketplaceStore store, SavedPriceService savedPrices,
    TimeProvider clock, ILogger<RegionalPriceRefreshWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RefreshAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = clock.GetUtcNow();
            var local = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "Asia/Kolkata");
            var nextLocal = new DateTimeOffset(local.Year, local.Month, local.Day, 6, 0, 0, local.Offset);
            if (nextLocal <= local) nextLocal = nextLocal.AddDays(1);
            await Task.Delay(nextLocal.ToUniversalTime() - now, stoppingToken);
            await RefreshAsync(stoppingToken);
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            var cars = await store.Cars.Find(Builders<Car>.Filter.Empty).ToListAsync(ct);
            foreach (var car in cars) await savedPrices.RefreshCarAsync(car, true, ct);
            logger.LogInformation("Regional pricing refresh completed for {CarCount} listings", cars.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception error) { logger.LogError(error, "Regional pricing refresh failed"); }
    }
}

public sealed class GeoLiteUpdateWorker(IConfiguration configuration, IHttpClientFactory clients,
    ILogger<GeoLiteUpdateWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await UpdateAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromDays(1), stoppingToken);
        }
    }

    private async Task UpdateAsync(CancellationToken ct)
    {
        var path = configuration["Pricing:GeoLiteDatabasePath"];
        var key = configuration["Pricing:GeoLiteLicenseKey"];
        var accountId = configuration["Pricing:GeoLiteAccountId"];
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(accountId)) return;
        if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(7)) return;
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var archive = Path.Combine(directory, "GeoLite2-City.download.tar.gz");
        var extract = Path.Combine(directory, "GeoLite2-City.extract");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "geoip/databases/GeoLite2-City/download?suffix=tar.gz");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes(accountId + ":" + key)));
            using var response = await clients.CreateClient("geolite-update").SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            await using (var output = File.Create(archive)) await response.Content.CopyToAsync(output, ct);
            if (Directory.Exists(extract)) Directory.Delete(extract, true);
            Directory.CreateDirectory(extract);
            await using (var compressed = File.OpenRead(archive))
            await using (var gzip = new GZipStream(compressed, CompressionMode.Decompress))
                await TarFile.ExtractToDirectoryAsync(gzip, extract, true, ct);
            var database = Directory.EnumerateFiles(extract, "GeoLite2-City.mmdb", SearchOption.AllDirectories).Single();
            File.Move(database, path, true);
            logger.LogInformation("GeoLite2 City database updated");
        }
        catch (Exception error) when (error is not OperationCanceledException)
        { logger.LogWarning("GeoLite2 update failed: {ErrorType}", error.GetType().Name); }
        finally
        {
            if (File.Exists(archive)) File.Delete(archive);
            if (Directory.Exists(extract)) Directory.Delete(extract, true);
        }
    }
}
