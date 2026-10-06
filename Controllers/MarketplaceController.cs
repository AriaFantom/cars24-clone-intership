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
public sealed class MarketplaceController(MarketplaceStore store, UserService users) : ControllerBase
{
    [HttpGet("saved-cars")]
    public async Task<IActionResult> SavedCars(CancellationToken ct) =>
        Ok((await store.SavedCars.Find(x => x.UserId == User.UserId()).ToListAsync(ct)).Select(x => x.CarId));

    [HttpPost("saved-cars/{carId}")]
    public async Task<IActionResult> SaveCar(string carId, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        if (await store.Cars.Find(x => x.Id == carId).AnyAsync(ct) is false) return NotFound();
        try { await store.SavedCars.InsertOneAsync(new SavedCar { CarId = carId, UserId = User.UserId() }, cancellationToken: ct); }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey) { }
        return NoContent();
    }

    [HttpPost("saved-cars/{carId}/remove")]
    public async Task<IActionResult> RemoveSavedCar(string carId, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        await store.SavedCars.DeleteOneAsync(x => x.CarId == carId && x.UserId == User.UserId(), ct);
        return NoContent();
    }

    [HttpPost("cars/{carId}/price")]
    public async Task<IActionResult> ChangePrice(string carId, [FromBody] PriceRequest request, CancellationToken ct)
    {
        if (!ObjectId.TryParse(carId, out _)) return BadRequest("Invalid car ID.");
        var car = await store.Cars.Find(x => x.Id == carId).FirstOrDefaultAsync(ct);
        if (car is null || car.SellerId != User.UserId()) return NotFound();
        if (car.Price == request.Price) return Conflict(new { message = "The price has not changed." });
        var watchers = request.Price < car.Price
            ? await store.SavedCars.Find(x => x.CarId == carId && x.UserId != User.UserId()).ToListAsync(ct)
            : [];
        var notices = watchers.Select(x => Notice(x.UserId, "priceDrop", "A saved car has a lower price",
            "/buy-car#car-" + carId, "car:" + carId)).ToArray();
        var update = Builders<Car>.Update.Set(x => x.Price, request.Price).Inc(x => x.Version, 1);
        if (notices.Length > 0) update = update.PushEach(x => x.PendingNotices, notices);
        var changed = await store.Cars.FindOneAndUpdateAsync(
            x => x.Id == carId && x.SellerId == User.UserId() && x.Version == car.Version,
            update, new FindOneAndUpdateOptions<Car> { ReturnDocument = ReturnDocument.After }, ct);
        return changed is null ? Conflict(new { message = "The listing changed. Reload and retry." }) : Ok(changed);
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
        var existing = await store.Offers.Find(x => x.CarId == request.CarId && x.BuyerId == User.UserId()).FirstOrDefaultAsync(ct);
        if (existing is null)
        {
            var offer = new Offer
            {
                CarId = request.CarId, BuyerId = User.UserId(), SellerId = car.SellerId,
                Amount = request.Amount, History = [new(request.Amount, "Pending", DateTime.UtcNow)],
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
}
