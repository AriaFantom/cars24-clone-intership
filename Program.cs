using backend.Models;
using backend.Services;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using backend.Security;
using Microsoft.AspNetCore.Antiforgery;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
        .AddEnvironmentVariables().AddCommandLine(args);

builder.AddApiSecurity();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddOptions<MongoSettings>()
    .Bind(builder.Configuration.GetSection(MongoSettings.SectionName))
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.ConnectionString), "MongoDB connection string is required")
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.DatabaseName), "MongoDB database name is required")
    .ValidateOnStart();

builder.Services.AddSingleton<IMongoClient>(serviceProvider =>
{
    var settings = MongoClientSettings.FromConnectionString(serviceProvider.GetRequiredService<IOptions<MongoSettings>>().Value.ConnectionString);
    settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
    return new MongoClient(settings);
});
builder.Services.AddSingleton(serviceProvider =>
    serviceProvider.GetRequiredService<IMongoClient>()
        .GetDatabase(serviceProvider.GetRequiredService<IOptions<MongoSettings>>().Value.DatabaseName));

builder.Services.AddSingleton<CarService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<MaintenanceEstimateService>();
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<BookingService>();
builder.Services.AddSingleton<AppointmentService>();
builder.Services.AddSingleton<MarketplaceStore>();
builder.Services.AddSingleton<FuelPriceService>();
builder.Services.AddSingleton<RegionalPricingService>();
builder.Services.AddSingleton<PricingQuoteService>();
builder.Services.AddSingleton<SavedPriceService>();
builder.Services.AddSingleton<CarSearchService>();
builder.Services.AddSingleton<LocationService>();
builder.Services.AddSingleton<StaffAccessService>();
builder.Services.AddSingleton<ServiceCatalogProvider>();
builder.Services.AddSingleton<RewardsService>();
builder.Services.AddHttpClient("fuel-prices", (services, client) =>
{
    client.BaseAddress = new Uri("https://api.apimitra.in/");
    client.Timeout = TimeSpan.FromSeconds(8);
    var key = services.GetRequiredService<IConfiguration>()["Pricing:FuelApiKey"]?.Trim();
    if (!string.IsNullOrEmpty(key)) client.DefaultRequestHeaders.Add("x-api-key", key);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("geolite-update", client =>
{
    client.BaseAddress = new Uri("https://download.maxmind.com/");
    client.Timeout = TimeSpan.FromMinutes(2);
});
builder.Services.AddHttpClient("fcm", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<FcmSender>();
builder.Services.AddHostedService<NotificationPipeline>();
builder.Services.AddHostedService<RegionalPriceRefreshWorker>();
builder.Services.AddHostedService<GeoLiteUpdateWorker>();
builder.Services.AddHostedService<SearchSnapshotWorker>();
builder.Services.AddHostedService<LocationDataInitializer>();
builder.Services.AddHostedService<RewardsHealthWorker>();

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    if (app.Configuration.GetValue<bool>("Security:HttpsTerminatedAtEdge"))
    {
        // The outer listener requires TLS before forwarding to Kestrel.
        app.Use((context, next) =>
        {
            context.Request.Scheme = Uri.UriSchemeHttps;
            return next(context);
        });
    }
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.CacheControl = "no-store";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/auth/csrf", (IAntiforgery antiforgery, HttpContext context) =>
    Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken }));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/db", async (IMongoDatabase database, CancellationToken cancellationToken) =>
{
    try
    {
        await database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: cancellationToken);
        return Results.Ok(new { status = "ok", database = "connected" });
    }
    catch (MongoException)
    {
        return Results.Problem("MongoDB is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (TimeoutException)
    {
        return Results.Problem("MongoDB is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();
