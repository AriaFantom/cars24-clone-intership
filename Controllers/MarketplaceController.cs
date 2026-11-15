using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Controllers;

[ApiController, Authorize, Route("api/marketplace")]
public sealed class MarketplaceController(MarketplaceStore store, UserService users,
    RegionalPricingService pricing, PricingQuoteService quotes, SavedPriceService savedPrices,
    CarSearchService search, LocationService locations) : ControllerBase
{
    [HttpGet("saved-cars")]
    public async Task<IActionResult> SavedCars(CancellationToken ct) =>
        Ok((await store.SavedCars.Find(x => x.UserId == User.UserId()).ToListAsync(ct)).Select(x => x.CarId));

    [HttpPost("saved-cars/{carId}")]
    public async Task<IActionResult> SaveCar(string carId, [FromBody] SaveCarRequest? request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        if (request?.RegionId is not null && !pricing.IsValidRegion(request.RegionId)) return BadRequest("Invalid region ID.");
        var car = await store.Cars.Find(x => x.Id == carId).FirstOrDefaultAsync(ct);
        if (car is null) return NotFound();
        var region = pricing.ResolveSaved(request?.RegionId, car.Location);
        var estimate = await pricing.EstimateAsync(car, region, ct);
        var saved = new SavedCar { CarId = carId, UserId = User.UserId(), PricingRegionId = estimate.RegionId,
            LastEffectivePrice = estimate.EffectivePrice, LastRulesVersion = estimate.RulesVersion };
        try { await store.SavedCars.InsertOneAsync(saved, cancellationToken: ct); }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            await store.SavedCars.UpdateOneAsync(x => x.CarId == carId && x.UserId == User.UserId(),
                Builders<SavedCar>.Update.Set(x => x.PricingRegionId, estimate.RegionId)
                    .Set(x => x.LastEffectivePrice, estimate.EffectivePrice)
                    .Set(x => x.LastRulesVersion, estimate.RulesVersion), cancellationToken: ct);
        }
        search.Invalidate();
        return NoContent();
    }

    [HttpPost("saved-cars/{carId}/remove")]
    public async Task<IActionResult> RemoveSavedCar(string carId, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        await store.SavedCars.DeleteOneAsync(x => x.CarId == carId && x.UserId == User.UserId(), ct);
        search.Invalidate();
        return NoContent();
    }

    [HttpPost("cars/{carId}/price")]
    public async Task<IActionResult> ChangePrice(string carId, [FromBody] PriceRequest request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        var car = await store.Cars.Find(x => x.Id == carId).FirstOrDefaultAsync(ct);
        if (car is null || car.SellerId != User.UserId()) return NotFound();
        if (car.Price == request.Price) return Conflict(new { message = "The price has not changed." });
        var update = Builders<Car>.Update.Set(x => x.Price, request.Price).Inc(x => x.Version, 1);
        var changed = await store.Cars.FindOneAndUpdateAsync(
            x => x.Id == carId && x.SellerId == User.UserId() && x.Version == car.Version,
            update, new FindOneAndUpdateOptions<Car> { ReturnDocument = ReturnDocument.After }, ct);
        if (changed is null) return Conflict(new { message = "The listing changed. Reload and retry." });
        await savedPrices.RefreshCarAsync(changed, true, ct);
        search.Invalidate();
        return Ok(changed);
    }

    [HttpPost("cars/{carId}/pricing-settings")]
    public async Task<IActionResult> PricingSettings(string carId, [FromBody] PricingSettingsInput request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        var car = await store.Cars.Find(x => x.Id == carId && x.SellerId == User.UserId()).FirstOrDefaultAsync(ct);
        if (car is null) return NotFound();
        if (!PricingSettingsInput.IsSupportedBodyType(request.BodyType)) return BadRequest("Unsupported body type.");
        long? minimum = request.Enabled ? request.MinimumPrice : null;
        long? maximum = request.Enabled ? request.MaximumPrice : null;
        if (request.Enabled && (minimum is null || maximum is null || minimum < 1 || maximum < minimum || maximum > 1_000_000_000))
            return BadRequest("Valid minimum and maximum prices are required.");
        var settingsUpdate = Builders<Car>.Update.Set(x => x.PricingSettings, new AutomaticPricingSettings
                { Enabled = request.Enabled, MinimumPrice = minimum, MaximumPrice = maximum })
            .Inc(x => x.Version, 1);
        if (request.BodyType is not null)
            settingsUpdate = settingsUpdate.Set(x => x.BodyType, request.BodyType.Trim());
        if (request.IsOffRoad is not null)
            settingsUpdate = settingsUpdate.Set(x => x.IsOffRoad, request.IsOffRoad);
        var changed = await store.Cars.FindOneAndUpdateAsync(
            x => x.Id == carId && x.SellerId == User.UserId() && x.Version == car.Version,
            settingsUpdate,
            new FindOneAndUpdateOptions<Car> { ReturnDocument = ReturnDocument.After }, ct);
        if (changed is null) return Conflict(new { message = "The listing changed. Reload and retry." });
        await savedPrices.RefreshCarAsync(changed, true, ct);
        search.Invalidate();
        return Ok(changed);
    }

    [HttpPost("cars/{carId}/location")]
    public async Task<IActionResult> ChangeLocation(string carId, [FromBody] ListingLocationRequest request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        var city = locations.Find(request.CityId);
        if (city is null) return BadRequest(new { message = "Choose a supported listing city." });
        var car = await store.Cars.Find(x => x.Id == carId && x.SellerId == User.UserId()).FirstOrDefaultAsync(ct);
        if (car is null) return NotFound();
        if (string.Equals(car.CityId, city.Id, StringComparison.OrdinalIgnoreCase))
            return Conflict(new { message = "The listing is already in that city." });
        var changed = await store.Cars.FindOneAndUpdateAsync(
            x => x.Id == carId && x.SellerId == User.UserId() && x.Version == car.Version,
            Builders<Car>.Update.Set(x => x.CityId, city.Id).Set(x => x.Location, city.Name).Inc(x => x.Version, 1),
            new FindOneAndUpdateOptions<Car> { ReturnDocument = ReturnDocument.After }, ct);
        if (changed is null) return Conflict(new { message = "The listing changed. Reload and retry." });
        search.Invalidate();
        return Ok(changed);
    }

    [HttpGet("offers")]
    public async Task<IActionResult> MyOffers(CancellationToken ct) =>
        Ok(await store.Offers.Find(x => x.BuyerId == User.UserId() || x.SellerId == User.UserId())
            .SortByDescending(x => x.CreatedAtUtc).Limit(100).ToListAsync(ct));

    [HttpPost("offers"), EnableRateLimiting("marketplace")]
    public async Task<IActionResult> SubmitOffer([FromBody] OfferRequest request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(request.CarId, out _)) return BadRequest("Invalid car ID.");
        var car = await store.Cars.Find(x => x.Id == request.CarId).FirstOrDefaultAsync(ct);
        if (car is null || string.IsNullOrEmpty(car.SellerId) || car.SellerId == User.UserId() ||
            await users.GetByIdAsync(car.SellerId, ct) is null) return BadRequest(new { message = "Offers are unavailable for this listing." });
        PricingQuotePayload quote;
        try { quote = quotes.Validate(request.QuoteToken, car, User.UserId()); }
        catch (InvalidOperationException error) { return Conflict(new { message = error.Message }); }
        var existing = await store.Offers.Find(x => x.CarId == request.CarId && x.BuyerId == User.UserId()).FirstOrDefaultAsync(ct);
        if (existing is null)
        {
            var offer = new Offer
            {
                CarId = request.CarId, BuyerId = User.UserId(), SellerId = car.SellerId,
                Amount = request.Amount, QuotedAskingPrice = quote.EffectivePrice,
                PricingRegionId = quote.RegionId, QuoteExpiresAtUtc = quote.ExpiresAtUtc,
                History = [new(request.Amount, "Pending", DateTime.UtcNow)],
                PendingNotices = [Notice(car.SellerId, "offer", "You received a private offer", "/dashboard#offers",
                    "offer:" + request.CarId + ":" + User.UserId())]
            };
            try { await store.Offers.InsertOneAsync(offer, cancellationToken: ct); return Ok(offer); }
            catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
            { return Conflict(new { message = "Your offer changed. Reload and retry." }); }
        }
        if (existing.Status == "Pending") return Conflict(new { message = "Revise your pending offer instead." });
        var reopened = await store.Offers.FindOneAndUpdateAsync(
            x => x.Id == existing.Id && x.Version == existing.Version && x.Status != "Pending",
            Builders<Offer>.Update.Set(x => x.Amount, request.Amount).Set(x => x.Status, "Pending")
                .Set(x => x.QuotedAskingPrice, quote.EffectivePrice).Set(x => x.PricingRegionId, quote.RegionId)
                .Set(x => x.QuoteExpiresAtUtc, quote.ExpiresAtUtc)
                .Inc(x => x.Version, 1)
                .Push(x => x.History, new OfferHistory(request.Amount, "Pending", DateTime.UtcNow))
                .Push(x => x.PendingNotices, Notice(existing.SellerId, "offer", "You received a private offer",
                    "/dashboard#offers", "offer:" + existing.Id)),
            new FindOneAndUpdateOptions<Offer> { ReturnDocument = ReturnDocument.After }, ct);
        return reopened is null ? Conflict(new { message = "Offer changed. Reload and retry." }) : Ok(reopened);
    }

    [HttpPost("offers/{id}/revise"), EnableRateLimiting("marketplace")]
    public async Task<IActionResult> ReviseOffer(string id, [FromBody] AmountRequest request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid offer ID.");
        var current = await store.Offers.Find(x => x.Id == id && x.BuyerId == User.UserId()).FirstOrDefaultAsync(ct);
        if (current is null) return NotFound();
        if (current.Status != "Pending" || current.Amount == request.Amount) return Conflict();
        var updated = await store.Offers.FindOneAndUpdateAsync(
            x => x.Id == id && x.BuyerId == User.UserId() && x.Version == current.Version && x.Status == "Pending",
            Builders<Offer>.Update.Set(x => x.Amount, request.Amount).Inc(x => x.Version, 1)
                .Push(x => x.History, new OfferHistory(request.Amount, "Revised", DateTime.UtcNow))
                .Push(x => x.PendingNotices, Notice(current.SellerId, "offer", "A private offer was revised",
                    "/dashboard#offers", "offer:" + id)),
            new FindOneAndUpdateOptions<Offer> { ReturnDocument = ReturnDocument.After }, ct);
        return updated is null ? Conflict() : Ok(updated);
    }

    [HttpPost("offers/{id}/{decision}"), EnableRateLimiting("marketplace")]
    public async Task<IActionResult> DecideOffer(string id, string decision, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid offer ID.");
        var status = decision switch { "accept" => "Accepted", "reject" => "Rejected", "withdraw" => "Withdrawn", _ => null };
        if (status is null) return NotFound();
        var current = await store.Offers.Find(x => x.Id == id).FirstOrDefaultAsync(ct);
        if (current is null || (decision == "withdraw" ? current.BuyerId : current.SellerId) != User.UserId()) return NotFound();
        if (current.Status != "Pending") return Conflict(new { message = "This offer is no longer pending." });
        var recipient = decision == "withdraw" ? current.SellerId : current.BuyerId;
        var updated = await store.Offers.FindOneAndUpdateAsync(
            x => x.Id == id && x.Status == "Pending" && x.Version == current.Version,
            Builders<Offer>.Update.Set(x => x.Status, status).Inc(x => x.Version, 1)
                .Push(x => x.History, new OfferHistory(current.Amount, status, DateTime.UtcNow))
                .Push(x => x.PendingNotices, Notice(recipient, "offer",
                    decision == "accept" ? "Your offer was accepted for discussion" : $"A private offer was {status.ToLowerInvariant()}",
                    "/dashboard#offers", "offer:" + id)),
            new FindOneAndUpdateOptions<Offer> { ReturnDocument = ReturnDocument.After }, ct);
        return updated is null ? Conflict() : Ok(updated);
    }

    internal static PendingNotice Notice(string recipient, string category, string title, string url, string key) =>
        new() { RecipientId = recipient, Category = category, Title = title, Url = url, EntityKey = key };
}

public sealed class PriceRequest { [Range(1, 1000000000)] public long Price { get; set; } }
public class AmountRequest { [Range(1, 1000000000)] public long Amount { get; set; } }
public sealed class OfferRequest : AmountRequest
{
    [Required] public string CarId { get; set; } = "";
    [Required] public string QuoteToken { get; set; } = "";
}
public sealed class SaveCarRequest { public string? RegionId { get; set; } }
public sealed class ListingLocationRequest
{
    [Required, StringLength(80)] public string CityId { get; set; } = "";
}
