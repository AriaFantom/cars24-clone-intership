using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using backend.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Services;

public sealed class NotificationPipeline(MarketplaceStore store, FcmSender sender,
    AttachmentScanner scanner, ILogger<NotificationPipeline> logger) : BackgroundService
{
    private bool _indexesReady;
    private DateTime _lastStatusAtUtc = DateTime.MinValue;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_indexesReady) { await store.EnsureIndexesAsync(stoppingToken); _indexesReady = true; }
                await DrainAsync(stoppingToken);
                await ReportStatusAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogError(error, "Notification pipeline pass failed"); }
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private async Task ReportStatusAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (now - _lastStatusAtUtc < TimeSpan.FromMinutes(1)) return;
        _lastStatusAtUtc = now;
        var pending = await store.Deliveries.CountDocumentsAsync(
            x => x.State == "Pending" || x.State == "Retry", cancellationToken: ct);
        var delayed = await store.Deliveries.CountDocumentsAsync(
            x => (x.State == "Pending" || x.State == "Retry") &&
                x.CreatedAtUtc < now.AddMinutes(-5) && x.NextAttemptAtUtc <= now,
            cancellationToken: ct);
        var scannerReady = await scanner.IsCleanAsync("scanner health check"u8.ToArray(), ct) == true;
        if (delayed > 0 || !scannerReady)
            logger.LogWarning("Marketplace health: push backlog {Pending}, delayed {Delayed}, scanner ready {ScannerReady}",
                pending, delayed, scannerReady);
        else
            logger.LogInformation("Marketplace health: push backlog {Pending}, delayed {Delayed}, scanner ready {ScannerReady}",
                pending, delayed, scannerReady);
    }

    private async Task DrainAsync(CancellationToken ct)
    {
        await MaterializeAsync(store.Appointments, x => x.PendingNotices, ct);
        await MaterializeAsync(store.Offers, x => x.PendingNotices, ct);
        await MaterializeAsync(store.Cars, x => x.PendingNotices, ct);
        await MaterializeAsync(store.Messages, x => x.PendingNotices, ct);
        await MaterializeAsync(store.SavedCars, x => x.PendingNotices, ct);
        await MaterializeAsync(store.DealCompletions, x => x.PendingNotices, ct);
        await MaterializeAsync(store.Vouchers, x => x.PendingNotices, ct);
        await CleanupUploadsAsync(ct);
        var unprepared = await store.Notifications.Find(x => !x.PushPrepared).Limit(100).ToListAsync(ct);
        foreach (var notification in unprepared)
        {
            var preferences = await GetPreferencesAsync(notification.UserId, ct);
            if (preferences.Push.GetValueOrDefault(notification.Category) && !preferences.PushPaused &&
                notification.CreatedAtUtc >= preferences.PushResumedAtUtc &&
                notification.CreatedAtUtc >= preferences.PushEnabledSince.GetValueOrDefault(notification.Category, DateTime.MinValue))
            {
                var devices = await store.Devices.Find(x => x.UserId == notification.UserId).ToListAsync(ct);
                foreach (var device in devices)
                {
                    try
                    {
                        await store.Deliveries.InsertOneAsync(new PushDelivery
                        {
                            NotificationId = notification.Id!, UserId = notification.UserId,
                            InstallationId = device.InstallationId, Category = notification.Category,
                            EntityKey = notification.EntityKey, Url = notification.Url,
                            CreatedAtUtc = notification.CreatedAtUtc
                        }, cancellationToken: ct);
                    }
                    catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey) { }
                }
            }
            await store.Notifications.UpdateOneAsync(x => x.Id == notification.Id,
                Builders<NotificationRecord>.Update.Set(x => x.PushPrepared, true), cancellationToken: ct);
        }
        for (var i = 0; i < 50; i++)
        {
            var now = DateTime.UtcNow;
            var filter = Builders<PushDelivery>.Filter.In(x => x.State, ["Pending", "Retry"]) &
                Builders<PushDelivery>.Filter.Lte(x => x.NextAttemptAtUtc, now) &
                (Builders<PushDelivery>.Filter.Eq(x => x.LeaseUntilUtc, null) |
                 Builders<PushDelivery>.Filter.Lte(x => x.LeaseUntilUtc, now));
            var job = await store.Deliveries.FindOneAndUpdateAsync(filter,
                Builders<PushDelivery>.Update.Set(x => x.LeaseUntilUtc, now.AddSeconds(40)),
                new FindOneAndUpdateOptions<PushDelivery> { ReturnDocument = ReturnDocument.After }, ct);
            if (job is null) break;
            await SendAsync(job, ct);
        }
    }

    private async Task MaterializeAsync<T>(IMongoCollection<T> collection, Func<T, List<PendingNotice>> notices, CancellationToken ct)
    {
        var documents = await collection.Find(Builders<T>.Filter.Exists("PendingNotices.0")).Limit(100).ToListAsync(ct);
        foreach (var document in documents)
        foreach (var pending in notices(document))
        {
            if (document is ChatMessage { ReadAtUtc: not null })
            {
                await RemovePendingAsync(collection, document, pending, ct);
                continue;
            }
            var preferences = await GetPreferencesAsync(pending.RecipientId, ct);
            var inApp = preferences.InApp.GetValueOrDefault(pending.Category) &&
                pending.CreatedAtUtc >= preferences.InAppEnabledSince.GetValueOrDefault(pending.Category, DateTime.MinValue);
            var push = preferences.Push.GetValueOrDefault(pending.Category) && !preferences.PushPaused &&
                pending.CreatedAtUtc >= preferences.PushResumedAtUtc &&
                pending.CreatedAtUtc >= preferences.PushEnabledSince.GetValueOrDefault(pending.Category, DateTime.MinValue);
            if (inApp || push)
            {
                try
                {
                    await store.Notifications.InsertOneAsync(new NotificationRecord
                    {
                        EventId = pending.EventId, UserId = pending.RecipientId,
                        Category = pending.Category, Title = pending.Title,
                        Url = pending.Url, EntityKey = pending.EntityKey,
                        CreatedAtUtc = pending.CreatedAtUtc, InAppEnabled = inApp
                    }, cancellationToken: ct);
                }
                catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey) { }
            }
            await RemovePendingAsync(collection, document, pending, ct);
        }
    }

    private static Task RemovePendingAsync<T>(IMongoCollection<T> collection, T document, PendingNotice pending, CancellationToken ct)
    {
        var id = (string?)typeof(T).GetProperty("Id")?.GetValue(document);
        return collection.UpdateOneAsync(Builders<T>.Filter.Eq("_id", ObjectId.Parse(id!)),
            Builders<T>.Update.PullFilter<PendingNotice>("PendingNotices", new BsonDocument("EventId", pending.EventId)), cancellationToken: ct);
    }

    private async Task SendAsync(PushDelivery job, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var notification = await store.Notifications.Find(x => x.Id == job.NotificationId).FirstOrDefaultAsync(ct);
        var device = await store.Devices.Find(x => x.InstallationId == job.InstallationId && x.UserId == job.UserId).FirstOrDefaultAsync(ct);
        var preferences = await GetPreferencesAsync(job.UserId, ct);
        string? terminal = null;
        if (notification is null || device is null || notification.ReadAtUtc is not null ||
            !preferences.Push.GetValueOrDefault(job.Category) || preferences.PushPaused ||
            job.CreatedAtUtc < preferences.PushResumedAtUtc ||
            job.CreatedAtUtc < preferences.PushEnabledSince.GetValueOrDefault(job.Category, DateTime.MinValue))
            terminal = "Cancelled";
        else if (now - job.CreatedAtUtc >= TimeSpan.FromHours(24)) terminal = "Expired";
        if (terminal is not null)
        {
            await FinishAsync(job, terminal, now, ct);
            return;
        }
        if (preferences.QuietHoursEnabled)
        {
            var next = QuietHours.NextAllowedUtc(now, preferences);
            if (next > now)
            {
                await store.Deliveries.UpdateOneAsync(x => x.Id == job.Id,
                    Builders<PushDelivery>.Update.Set(x => x.NextAttemptAtUtc, next)
                        .Set(x => x.LeaseUntilUtc, null), cancellationToken: ct);
                return;
            }
        }
        var newer = await store.Deliveries.Find(x => x.UserId == job.UserId && x.InstallationId == job.InstallationId &&
            x.EntityKey == job.EntityKey && x.CreatedAtUtc > job.CreatedAtUtc &&
            (x.State == "Pending" || x.State == "Retry")).AnyAsync(ct);
        if (newer) { await FinishAsync(job, "Superseded", now, ct); return; }
        var outcome = await sender.SendAsync(job.InstallationId, job.Url, job.EntityKey, ct);
        if (outcome.Result == PushSendResult.Invalid)
        {
            await store.Devices.DeleteOneAsync(x => x.InstallationId == job.InstallationId && x.UserId == job.UserId, ct);
            await FinishAsync(job, "InvalidDevice", now, ct);
        }
        else if (outcome.Result == PushSendResult.Accepted || outcome.Result == PushSendResult.Simulated)
            await FinishAsync(job, outcome.Result.ToString(), now, ct);
        else
        {
            var delay = Math.Min(3600, Math.Pow(2, Math.Min(job.Attempts + 1, 10)) * 5 + Random.Shared.Next(0, 10));
            var next = outcome.RetryAtUtc is { } suggested && suggested > now.AddSeconds(delay)
                ? suggested : now.AddSeconds(delay);
            await store.Deliveries.UpdateOneAsync(x => x.Id == job.Id,
                Builders<PushDelivery>.Update.Set(x => x.State, "Retry")
                    .Set(x => x.NextAttemptAtUtc, next)
                    .Set(x => x.LeaseUntilUtc, null).Inc(x => x.Attempts, 1), cancellationToken: ct);
        }
    }

    private Task FinishAsync(PushDelivery job, string state, DateTime now, CancellationToken ct) =>
        store.Deliveries.UpdateOneAsync(x => x.Id == job.Id,
            Builders<PushDelivery>.Update.Set(x => x.State, state).Set(x => x.LeaseUntilUtc, null)
                .Set(x => x.NextAttemptAtUtc, now), cancellationToken: ct);

    private async Task CleanupUploadsAsync(CancellationToken ct)
    {
        var old = await store.FileMetadata.Find(
            Builders<BsonDocument>.Filter.Lt("metadata.stagedAtUtc", DateTime.UtcNow.AddHours(-24)))
            .Limit(20).ToListAsync(ct);
        foreach (var file in old)
        {
            var id = file["_id"].AsObjectId;
            var conversation = file["metadata"]["conversationId"].AsString;
            if (!await store.Messages.Find(x => x.ConversationId == conversation && x.AttachmentIds.Contains(id.ToString())).AnyAsync(ct))
                await store.Files.DeleteAsync(id, ct);
        }
    }

    private async Task<NotificationPreferences> GetPreferencesAsync(string userId, CancellationToken ct) =>
        await store.Preferences.Find(x => x.UserId == userId).FirstOrDefaultAsync(ct)
            ?? new NotificationPreferences { UserId = userId };
}

public static class QuietHours
{
    public static DateTime NextAllowedUtc(DateTime nowUtc, NotificationPreferences preferences)
    {
        if (!preferences.QuietHoursEnabled ||
            !TimeOnly.TryParseExact(preferences.QuietStart, "HH:mm", out var start) ||
            !TimeOnly.TryParseExact(preferences.QuietEnd, "HH:mm", out var end) || start == end)
            return nowUtc;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(preferences.TimeZone);
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone);
        var time = TimeOnly.FromDateTime(local);
        var overnight = start > end;
        var inQuiet = overnight ? time >= start || time < end : time >= start && time < end;
        if (!inQuiet) return nowUtc;
        var endDate = DateOnly.FromDateTime(local);
        if (overnight && time >= start) endDate = endDate.AddDays(1);
        var candidate = endDate.ToDateTime(end, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(candidate)) candidate = candidate.AddMinutes(1);
        if (zone.IsAmbiguousTime(candidate))
            return new DateTimeOffset(candidate, zone.GetAmbiguousTimeOffsets(candidate).Min()).UtcDateTime;
        return TimeZoneInfo.ConvertTimeToUtc(candidate, zone);
    }
}

public enum PushSendResult { Accepted, Simulated, Invalid, Retry }
public sealed record PushSendOutcome(PushSendResult Result, DateTime? RetryAtUtc = null);

public sealed class FcmSender(IConfiguration configuration, IHttpClientFactory factory, ILogger<FcmSender> logger)
{
    private string? _accessToken;
    private DateTime _tokenExpiresUtc;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);

    public async Task<PushSendOutcome> SendAsync(string installationId, string path, string entityKey, CancellationToken ct)
    {
        var credentialPath = configuration["Firebase:ServiceAccountPath"];
        var projectId = configuration["Firebase:ProjectId"];
        if (string.IsNullOrWhiteSpace(credentialPath) || string.IsNullOrWhiteSpace(projectId))
            return new(PushSendResult.Simulated);
        try
        {
            var token = await AccessTokenAsync(credentialPath, ct);
            var client = factory.CreateClient("fcm");
            var frontend = configuration["Firebase:FrontendOrigin"]?.TrimEnd('/') ?? "";
            var payload = JsonSerializer.Serialize(new { message = new
            {
                token = installationId,
                data = new { url = path, eventId = entityKey },
                webpush = new
                {
                    headers = new Dictionary<string,string> { ["TTL"] = "86400" },
                    notification = new { title = "Cars24 update", body = "Open the app to see your update." },
                    fcm_options = new { link = frontend + path }
                }
            }});
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(projectId)}/messages:send")
            { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return new(PushSendResult.Accepted);
            var responseBody = await response.Content.ReadAsStringAsync(ct);
            if (responseBody.Contains("UNREGISTERED", StringComparison.Ordinal) ||
                responseBody.Contains("SENDER_ID_MISMATCH", StringComparison.Ordinal))
                return new(PushSendResult.Invalid);
            logger.LogWarning("FCM send returned {StatusCode}", (int)response.StatusCode);
            var retry = response.Headers.RetryAfter?.Date?.UtcDateTime ??
                (response.Headers.RetryAfter?.Delta is { } delta ? DateTime.UtcNow.Add(delta) : null);
            return new(PushSendResult.Retry, retry);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("FCM send failed: {ErrorType}", error.GetType().Name);
            return new(PushSendResult.Retry);
        }
    }

    private async Task<string> AccessTokenAsync(string path, CancellationToken ct)
    {
        if (_accessToken is not null && _tokenExpiresUtc > DateTime.UtcNow.AddMinutes(3)) return _accessToken;
        await _tokenGate.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && _tokenExpiresUtc > DateTime.UtcNow.AddMinutes(3)) return _accessToken;
            using var account = JsonDocument.Parse(await File.ReadAllTextAsync(path, ct));
            var root = account.RootElement;
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var header = Base64Url(Encoding.UTF8.GetBytes("{\"alg\":\"RS256\",\"typ\":\"JWT\"}"));
            var claims = Base64Url(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {
                iss = root.GetProperty("client_email").GetString(),
                scope = "https://www.googleapis.com/auth/firebase.messaging",
                aud = "https://oauth2.googleapis.com/token", iat = now, exp = now + 3600
            })));
            var unsigned = header + "." + claims;
            using var rsa = RSA.Create();
            rsa.ImportFromPem(root.GetProperty("private_key").GetString());
            var assertion = unsigned + "." + Base64Url(rsa.SignData(Encoding.UTF8.GetBytes(unsigned),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            using var response = await factory.CreateClient("fcm").PostAsync("https://oauth2.googleapis.com/token",
                new FormUrlEncodedContent(new Dictionary<string,string> {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion
                }), ct);
            response.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            _accessToken = result.RootElement.GetProperty("access_token").GetString()!;
            _tokenExpiresUtc = DateTime.UtcNow.AddSeconds(result.RootElement.GetProperty("expires_in").GetInt32());
            return _accessToken;
        }
        finally { _tokenGate.Release(); }
    }
}
