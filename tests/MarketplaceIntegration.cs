using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using backend.Models;
using backend.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;

internal static class MarketplaceIntegration
{
    public static async Task RunAsync(string repositoryRoot)
    {
        var config = new ConfigurationBuilder().SetBasePath(repositoryRoot)
            .AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables().Build();
        var connection = config["MongoSettings:ConnectionString"] ??
            throw new InvalidOperationException("Configure the local replica set first.");
        var settings = MongoClientSettings.FromConnectionString(connection);
        if (settings.Servers.Any(x => x.Host is not ("localhost" or "127.0.0.1" or "::1")))
            throw new InvalidOperationException("Integration checks require a local MongoDB replica set.");
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        var client = new MongoClient(settings);
        var databaseName = "cars24_checks_" + Guid.NewGuid().ToString("N");
        var store = new MarketplaceStore(client.GetDatabase(databaseName));
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await CheckRewardsAsync(client, store, timeout.Token);
            await CheckSearchAsync(repositoryRoot, connection, store, timeout.Token);
        }
        finally
        {
            // This name is generated for this run and never taken from configuration.
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await client.DropDatabaseAsync(databaseName, cleanup.Token);
        }
    }

    private static async Task CheckRewardsAsync(IMongoClient client, MarketplaceStore store, CancellationToken ct)
    {
        var reviewer = Account("reviewer", "01");
        var seller = Account("seller", "02");
        var advocate = Account("advocate", "03");
        var buyer = Account("buyer", "04");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Rewards:StaffUserIds:0"] = reviewer.Id,
            ["Rewards:StaffUserIds:1"] = seller.Id,
            ["Cors:AllowedOrigins:0"] = "https://example.test"
        }).Build();
        var catalog = new ServiceCatalogProvider(new ServiceCatalog
        {
            Version = "integration-fixture",
            Services = [new() { Id = "fixture", Name = "Test voucher", Description = "Test only",
                PointCost = 300, FulfillmentInstructions = "Integration test only", Enabled = true }]
        });
        var users = new UserService(store.Database);
        var staff = new StaffAccessService(configuration);
        var rewards = new RewardsService(store, users, client, staff, catalog, configuration, TimeProvider.System,
            NullLogger<RewardsService>.Instance);
        Check(await rewards.TransactionsAvailableAsync(ct), "MongoDB supports transactions");
        foreach (var account in new[] { reviewer, seller, advocate }) await rewards.RegisterAsync(account, null, ct);
        var referral = await rewards.ReferralDetailsAsync(advocate.Id!, ct);
        Check(referral.Link.StartsWith("https://example.test/dashboard?ref=", StringComparison.Ordinal), "configured referral origin");
        await rewards.RegisterAsync(buyer, referral.Code.ToLowerInvariant(), ct);
        Check((await rewards.ReferralDetailsAsync(buyer.Id!, ct)).Attribution?.ReferrerUserId == advocate.Id,
            "signup attribution persisted");

        var car = new Car { SellerId = seller.Id, Title = "Integration car", CityId = "city-kolkata" };
        await store.Cars.InsertOneAsync(car, cancellationToken: ct);
        var conversation = new Conversation { CarId = car.Id!, BuyerId = buyer.Id!, SellerId = seller.Id! };
        await store.Conversations.InsertOneAsync(conversation, cancellationToken: ct);
        var deal = await rewards.ProposeAsync(buyer.Id!, "conversation", conversation.Id!, ct);
        await RejectsAsync<InvalidOperationException>(() => rewards.ApproveAsync(deal.Id!, reviewer.Id!, "review", "fixture", ct));
        await rewards.ConfirmAsync(deal.Id!, seller.Id!, ct);
        await RejectsAsync<UnauthorizedAccessException>(() => rewards.ApproveAsync(deal.Id!, advocate.Id!, "review", "fixture", ct));
        await RejectsAsync<InvalidOperationException>(() => rewards.ApproveAsync(deal.Id!, seller.Id!, "review", "fixture", ct));
        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => rewards.ApproveAsync(deal.Id!, reviewer.Id!, "review", "fixture", ct)));
        Check(await Balance(buyer) == 500 && await Balance(advocate) == 500, "exactly one reward per party");
        Check(await store.Cars.Find(x => x.Id == car.Id && x.IsSold).AnyAsync(ct), "approved listing sold");

        var buyerRequests = await Task.WhenAll(
            rewards.RedeemAsync(buyer.Id!, "fixture", "same-fixture-key", ct),
            rewards.RedeemAsync(buyer.Id!, "fixture", "same-fixture-key", ct));
        var buyerVoucher = buyerRequests[0];
        Check(buyerRequests[1].Id == buyerVoucher.Id && await Balance(buyer) == 200,
            "concurrent retries create one voucher and one debit");
        var advocateVoucher = await rewards.RedeemAsync(advocate.Id!, "fixture", "same-fixture-key", ct);
        Check((await rewards.RedeemAsync(buyer.Id!, "fixture", "same-fixture-key", ct)).Id == buyerVoucher.Id,
            "idempotent redemption is scoped to the requester");
        await RejectsAsync<InvalidOperationException>(() =>
            rewards.RedeemAsync(buyer.Id!, "other-service", "same-fixture-key", ct));
        catalog.Catalog.Services[0].Enabled = false;
        Check((await rewards.RedeemAsync(buyer.Id!, "fixture", "same-fixture-key", ct)).Id == buyerVoucher.Id,
            "retry retrieves existing voucher after its service is disabled");
        catalog.Catalog.Services[0].Enabled = true;
        await RejectsAsync<InvalidOperationException>(() => rewards.RedeemAsync(buyer.Id!, "fixture", "another-fixture-key", ct));
        await rewards.DecideVoucherAsync(advocateVoucher.Id!, reviewer.Id!, "fulfill", "fixture", true, ct);
        await RejectsAsync<InvalidOperationException>(() => rewards.DecideVoucherAsync(advocateVoucher.Id!, advocate.Id!, "cancel", "fixture", false, ct));
        await rewards.ReverseAsync(deal.Id!, reviewer.Id!, "reverse", "fixture", ct);
        await rewards.ReverseAsync(deal.Id!, reviewer.Id!, "reverse", "fixture", ct);
        Check(await Balance(buyer) == -300 && await Balance(advocate) == -300, "reversal preserves spending and creates recovery");
        await rewards.DecideVoucherAsync(buyerVoucher.Id!, buyer.Id!, "cancel", "fixture", false, ct);
        await rewards.DecideVoucherAsync(buyerVoucher.Id!, buyer.Id!, "cancel", "fixture", false, ct);
        Check(await Balance(buyer) == 0, "voucher cancellation refunds exactly once");

        var timestamp = DateTime.UtcNow.AddDays(-1);
        await store.WalletLedger.InsertManyAsync(Enumerable.Range(0, 40).Select(i =>
            new WalletLedgerEntry { UserId = buyer.Id!, EventKey = $"fixture-history-{i}", CreatedAtUtc = timestamp }), cancellationToken: ct);
        var first = await rewards.WalletAsync(buyer.Id!, 0, null, ct);
        var second = await rewards.WalletAsync(buyer.Id!, 0, first.NextCursor, ct);
        Check(first.Entries.Count == 30 && second.Entries.Count > 0 && second.NextCursor is null &&
            !first.Entries.Select(x => x.Id).Intersect(second.Entries.Select(x => x.Id)).Any(), "stable wallet pagination across timestamp ties");
        await RejectsAsync<ArgumentException>(() => rewards.WalletAsync(advocate.Id!, 0, first.NextCursor, ct));
        Console.WriteLine("MongoDB integration passed: staff restrictions, paired rewards, voucher fulfillment, refunds, reversals, and wallet pagination.");

        async Task<int> Balance(User account) => (await rewards.WalletAsync(account.Id!, 0, null, ct)).Wallet.Balance;
    }

    private static async Task CheckSearchAsync(string root, string connection, MarketplaceStore store, CancellationToken ct)
    {
        var cities = new[] { ("Kolkata", "city-kolkata"), ("Bengaluru", "city-bengaluru"), ("Mumbai", "city-mumbai") };
        await store.Cars.InsertManyAsync(Enumerable.Range(0, 10_000).Select(i =>
        {
            var (name, cityId) = cities[i % cities.Length];
            var model = i % 2 == 0 ? "Nexon" : "City";
            var brand = i % 2 == 0 ? "Tata" : "Honda";
            return new Car { Title = $"{brand} {model} performance fixture {i}", Location = name, CityId = cityId,
                Price = 550_000 + i * 20, Brand = brand, Model = model, Specs = new CarSpecs
                { Year = 2021, Km = 30_000 + i, Fuel = "Petrol", Transmission = "Manual" } };
        }), cancellationToken: ct);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(CarSearchService).Assembly.Location);
        start.ArgumentList.Add("--urls");
        start.ArgumentList.Add($"http://127.0.0.1:{port}");
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["AllowedHosts"] = "127.0.0.1";
        start.Environment["Cors__AllowedOrigins__0"] = "https://cars24.example.test";
        start.Environment["Security__HttpsTerminatedAtEdge"] = "true";
        start.Environment["Security__PersistDataProtectionKeysInMongo"] = "true";
        start.Environment["Security__DataProtectionKeysPath"] = "";
        start.Environment["MongoSettings__ConnectionString"] = connection;
        start.Environment["MongoSettings__DatabaseName"] = store.Database.DatabaseNamespace.DatabaseName;
        start.Environment["Firebase__ProjectId"] = "";
        start.Environment["Firebase__ServiceAccountPath"] = "";
        start.Environment["Pricing__GeoLiteLicenseKey"] = "";
        using var server = Process.Start(start) ?? throw new InvalidOperationException("Could not start the isolated API.");
        server.BeginOutputReadLine();
        server.BeginErrorReadLine();
        using var api = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            var ready = false;
            for (var attempt = 0; !server.HasExited && attempt < 100 && !ready; attempt++)
            {
                try { using var health = await api.GetAsync("/health/db", ct); ready = health.IsSuccessStatusCode; }
                catch (HttpRequestException) { }
                if (!ready) await Task.Delay(100, ct);
            }
            Check(ready, "isolated API is ready");
            using var csrf = await api.GetAsync("/api/auth/csrf", ct);
            Check(csrf.IsSuccessStatusCode && csrf.Headers.TryGetValues("Set-Cookie", out var cookies) &&
                cookies.Any(cookie => cookie.StartsWith("__Host-cars24.csrf=", StringComparison.Ordinal) &&
                    cookie.Contains("secure", StringComparison.OrdinalIgnoreCase)),
                "HTTPS edge mode emits secure CSRF cookies");
            var keys = store.Database.GetCollection<BsonDocument>("aspNetDataProtectionKeys");
            Check(await keys.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: ct) > 0,
                "production data protection key is persisted to MongoDB");
            using var staff = await api.GetAsync("/api/staff/deals", ct);
            Check(staff.StatusCode == HttpStatusCode.Unauthorized, "staff API requires authentication");
            var search = new List<double>();
            var suggestions = new List<double>();
            for (var i = -6; i < 60; i++)
            {
                var cityId = cities[(i + 6) % cities.Length].Item2;
                var query = i % 2 == 0 ? "tata%20nex" : "honda%20cit";
                var elapsed = await MeasureAsync($"/api/cars/search?cityId={cityId}&q={query}&fuel=Petrol&maxPrice=900000", "results");
                var autocomplete = await MeasureAsync($"/api/cars/suggestions?cityId={cityId}&query={query}", "suggestions");
                if (i >= 0) { search.Add(elapsed); suggestions.Add(autocomplete); }
            }
            var searchP95 = P95(search);
            var suggestionsP95 = P95(suggestions);
            Console.WriteLine($"10,000 MongoDB fixtures across three cities: warm HTTP p95 search {searchP95:F1} ms, suggestions {suggestionsP95:F1} ms (60 requests each).");
            Check(searchP95 < 500 && suggestionsP95 < 200, "search and suggestion latency targets");
        }
        finally
        {
            if (!server.HasExited) server.Kill(entireProcessTree: true);
            await server.WaitForExitAsync();
        }

        async Task<double> MeasureAsync(string route, string resultKey)
        {
            var startTime = Stopwatch.GetTimestamp();
            var response = await api.GetByteArrayAsync(route, ct);
            var elapsed = Stopwatch.GetElapsedTime(startTime).TotalMilliseconds;
            using var json = JsonDocument.Parse(response);
            Check(json.RootElement.GetProperty(resultKey).GetArrayLength() > 0, $"fixture endpoint returned {resultKey}");
            return elapsed;
        }
    }

    private static User Account(string name, string phoneSuffix) => new()
    {
        Id = ObjectId.GenerateNewId().ToString(), FullName = name, Email = $"{name}@example.test",
        NormalizedEmail = $"{name}@example.test", Phone = "9198765432" + phoneSuffix, NormalizedPhone = "9198765432" + phoneSuffix
    };

    private static double P95(List<double> samples) => samples.Order().ElementAt((int)Math.Ceiling(samples.Count * .95) - 1);
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException($"Integration check failed: {name}");
    }

    private static async Task RejectsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
