using backend.Models;
using backend.Services;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddOptions<MongoSettings>()
    .Bind(builder.Configuration.GetSection(MongoSettings.SectionName))
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.ConnectionString), "MongoDB connection string is required")
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.DatabaseName), "MongoDB database name is required")
    .ValidateOnStart();

builder.Services.AddSingleton<IMongoClient>(serviceProvider =>
    new MongoClient(serviceProvider.GetRequiredService<IOptions<MongoSettings>>().Value.ConnectionString));
builder.Services.AddSingleton(serviceProvider =>
    serviceProvider.GetRequiredService<IMongoClient>()
        .GetDatabase(serviceProvider.GetRequiredService<IOptions<MongoSettings>>().Value.DatabaseName));

builder.Services.AddSingleton<CarService>();
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<BookingService>();
builder.Services.AddSingleton<AppointmentService>();

builder.Services.AddCors(options => options.AddPolicy("Frontend", policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:3000"])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("Frontend");
app.MapControllers();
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
});

app.Run();
