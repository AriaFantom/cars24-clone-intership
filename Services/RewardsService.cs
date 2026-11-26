using System.Security.Cryptography;
using System.Text.Json;
using backend.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Services;

public sealed class RewardsUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
public sealed record EligibleDealSource(string SourceType, string SourceId, string CarId, string CarTitle, string Role, string Description);

public sealed class StaffAccessService(IConfiguration configuration)
{
    public bool IsStaff(string userId) => configuration.GetSection("Rewards:StaffUserIds").Get<string[]>()?
        .Contains(userId, StringComparer.Ordinal) == true;
}

public sealed class ServiceCatalogProvider
{
    private readonly Lazy<ServiceCatalog> _catalog;

    public ServiceCatalogProvider(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var file = configuration["Rewards:CatalogPath"];
        var path = Path.Combine(environment.ContentRootPath,
            string.IsNullOrWhiteSpace(file) ? Path.Combine("Rewards", "catalog.v1.json") : file);
        _catalog = new(() => Validate(JsonSerializer.Deserialize<ServiceCatalog>(File.ReadAllText(path),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidOperationException("Service catalog is empty.")));
    }

    internal ServiceCatalogProvider(ServiceCatalog catalog) => _catalog = new(() => Validate(catalog));

    public ServiceCatalog Catalog => _catalog.Value;

    private static ServiceCatalog Validate(ServiceCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(catalog.Version) || catalog.Services.Any(x => string.IsNullOrWhiteSpace(x.Id)) ||
            catalog.Services.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != catalog.Services.Count)
            throw new InvalidOperationException("Service catalog needs a version and unique service IDs.");
        if (catalog.Services.Any(x => x.Enabled && (x.PointCost <= 0 || string.IsNullOrWhiteSpace(x.Name) ||
            string.IsNullOrWhiteSpace(x.Description) || string.IsNullOrWhiteSpace(x.FulfillmentInstructions))))
            throw new InvalidOperationException("Each enabled service needs a name, description, point cost and fulfillment instructions.");
        return catalog;
    }
}

public sealed class RewardsService(MarketplaceStore store, UserService users, IMongoClient client,
    StaffAccessService staff, ServiceCatalogProvider catalog, IConfiguration configuration, TimeProvider clock,
    ILogger<RewardsService> logger)
{
    private const int RewardPoints = 500;
    private readonly Lazy<Task> _indexes = new(() => store.EnsureIndexesAsync(CancellationToken.None));
    private DateTime _capabilityCheckedAt;
    private bool _transactionsAvailable;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<bool> TransactionsAvailableAsync(CancellationToken ct)
    {
        if (Now - _capabilityCheckedAt < TimeSpan.FromMinutes(1)) return _transactionsAvailable;
        try
        {
            var hello = await store.Database.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1), cancellationToken: ct);
            _transactionsAvailable = hello.Contains("logicalSessionTimeoutMinutes") &&
                (hello.Contains("setName") || hello.GetValue("msg", "").AsString == "isdbgrid");
        }
        catch (Exception error) when (error is MongoException or TimeoutException)
        {
            logger.LogWarning("Rewards transaction capability check failed: {ErrorType}", error.GetType().Name);
            _transactionsAvailable = false;
        }
        _capabilityCheckedAt = Now;
        return _transactionsAvailable;
    }

    public async Task<User> RegisterAsync(User user, string? referralCode, CancellationToken ct)
    {
        await users.EnsureIndexesAsync();
        if (string.IsNullOrWhiteSpace(referralCode)) { await users.CreateAsync(user, ct); return user; }
        await EnsureAvailableAsync(ct);
        var code = UserService.NormalizeReferralCode(referralCode);
        var referrer = await users.GetByReferralCodeAsync(code, ct)
            ?? throw new ArgumentException("Referral code was not found.", nameof(referralCode));
        if (SameIdentity(user, referrer)) throw new ArgumentException("This referral code cannot be used for this account.", nameof(referralCode));
        return await InTransactionAsync(async session =>
        {
            await users.Collection.InsertOneAsync(session, user, cancellationToken: ct);
            await store.ReferralAttributions.InsertOneAsync(session, new ReferralAttribution
            {
                ReferredUserId = user.Id!, ReferrerUserId = referrer.Id!, ReferralCodeSnapshot = code, CreatedAtUtc = Now
            }, cancellationToken: ct);
            return user;
        }, ct);
    }

    public async Task<(string Code, string Link, ReferralAttribution? Attribution)> ReferralDetailsAsync(string userId, CancellationToken ct)
    {
        await _indexes.Value;
        var user = await users.GetByIdAsync(userId, ct) ?? throw new KeyNotFoundException();
        var code = user.ReferralCode;
        while (string.IsNullOrEmpty(code))
        {
            var candidate = CreateCode();
            try
            {
                var updated = await users.Collection.FindOneAndUpdateAsync(x => x.Id == userId && x.ReferralCode == null,
                    Builders<User>.Update.Set(x => x.ReferralCode, candidate),
                    new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.After }, ct);
                code = updated?.ReferralCode ?? (await users.GetByIdAsync(userId, ct))?.ReferralCode;
            }
            catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey) { }
        }
        var origin = configuration["Cors:AllowedOrigins:0"]?.TrimEnd('/') ?? "http://localhost:3000";
        var attribution = await store.ReferralAttributions.Find(x => x.ReferredUserId == userId).FirstOrDefaultAsync(ct);
        return (code!, $"{origin}/dashboard?ref={Uri.EscapeDataString(code!)}", attribution);
    }

    public async Task<List<EligibleDealSource>> EligibleSourcesAsync(string userId, CancellationToken ct)
    {
        var result = new List<EligibleDealSource>();
        foreach (var item in await store.Bookings.Find(x => x.UserId == userId).SortByDescending(x => x.CreatedAtUtc).Limit(50).ToListAsync(ct))
            await AddSource(result, "booking", item.Id!, item.CarId, userId, ct);
        foreach (var item in await store.Offers.Find(x => x.Status == "Accepted" && (x.BuyerId == userId || x.SellerId == userId)).Limit(50).ToListAsync(ct))
            await AddSource(result, "offer", item.Id!, item.CarId, userId, ct);
        foreach (var item in await store.Conversations.Find(x => x.BuyerId == userId || x.SellerId == userId).Limit(50).ToListAsync(ct))
            await AddSource(result, "conversation", item.Id!, item.CarId, userId, ct);
        return result;
    }

    private async Task AddSource(List<EligibleDealSource> result, string type, string id, string carId, string userId, CancellationToken ct)
    {
        var car = await store.Cars.Find(x => x.Id == carId).FirstOrDefaultAsync(ct);
        if (car is null || car.IsSold || string.IsNullOrEmpty(car.SellerId)) return;
        result.Add(new(type, id, carId, car.Title, car.SellerId == userId ? "Seller" : "Buyer",
            type == "booking" ? "Booking request" : type == "offer" ? "Accepted private offer" : "Buyer and seller conversation"));
    }

    public async Task<DealCompletion> ProposeAsync(string userId, string sourceType, string sourceId, CancellationToken ct)
    {
        await _indexes.Value;
        if (!ObjectId.TryParse(sourceId, out _)) throw new ArgumentException("Invalid source.");
        var relation = await ResolveRelationship(sourceType, sourceId, ct);
        if (relation is null || (relation.Value.Buyer != userId && relation.Value.Seller != userId)) throw new KeyNotFoundException();
        var car = await store.Cars.Find(x => x.Id == relation.Value.Car).FirstOrDefaultAsync(ct);
        if (car is null || car.IsSold) throw new InvalidOperationException("This listing is no longer eligible.");
        var existing = await store.DealCompletions.Find(x => x.SourceType == sourceType && x.SourceId == sourceId).FirstOrDefaultAsync(ct);
        if (existing is not null) return existing;
        var now = Now;
        var deal = new DealCompletion
        {
            CarId = relation.Value.Car, BuyerId = relation.Value.Buyer, SellerId = relation.Value.Seller,
            SourceType = sourceType, SourceId = sourceId, ProposedByUserId = userId, CreatedAtUtc = now,
            BuyerConfirmedAtUtc = relation.Value.Buyer == userId ? now : null,
            SellerConfirmedAtUtc = relation.Value.Seller == userId ? now : null,
            PendingNotices = [Notice(relation.Value.Buyer == userId ? relation.Value.Seller : relation.Value.Buyer,
                "A deal completion is waiting for your confirmation", "deal:" + relation.Value.Car)]
        };
        try { await store.DealCompletions.InsertOneAsync(deal, cancellationToken: ct); return deal; }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
        { return await store.DealCompletions.Find(x => x.SourceType == sourceType && x.SourceId == sourceId).FirstAsync(ct); }
    }

    public async Task<DealCompletion> ConfirmAsync(string dealId, string userId, CancellationToken ct)
    {
        var deal = await ParticipantDeal(dealId, userId, ct);
        if (deal.Status != "PendingConfirmations") return deal;
        var buyer = deal.BuyerId == userId;
        if (buyer ? deal.BuyerConfirmedAtUtc is not null : deal.SellerConfirmedAtUtc is not null) return deal;
        var otherConfirmed = buyer ? deal.SellerConfirmedAtUtc is not null : deal.BuyerConfirmedAtUtc is not null;
        var update = buyer ? Builders<DealCompletion>.Update.Set(x => x.BuyerConfirmedAtUtc, Now) : Builders<DealCompletion>.Update.Set(x => x.SellerConfirmedAtUtc, Now);
        update = update.Set(x => x.Status, otherConfirmed ? "AwaitingReview" : "PendingConfirmations").Inc(x => x.Version, 1)
            .Push(x => x.PendingNotices, Notice(buyer ? deal.SellerId : deal.BuyerId,
                otherConfirmed ? "Your completed deal is awaiting staff review" : "The other participant confirmed the deal", "deal:" + deal.Id));
        return await store.DealCompletions.FindOneAndUpdateAsync(x => x.Id == deal.Id && x.Version == deal.Version && x.Status == "PendingConfirmations",
            update, new FindOneAndUpdateOptions<DealCompletion> { ReturnDocument = ReturnDocument.After }, ct)
            ?? throw new InvalidOperationException("The deal changed. Reload and retry.");
    }

    public async Task<DealCompletion> CancelAsync(string dealId, string userId, CancellationToken ct)
    {
        var deal = await ParticipantDeal(dealId, userId, ct);
        if (deal.Status == "Cancelled") return deal;
        if (deal.Status is not ("PendingConfirmations" or "AwaitingReview")) throw new InvalidOperationException("This deal can no longer be cancelled.");
        return await store.DealCompletions.FindOneAndUpdateAsync(x => x.Id == deal.Id && x.Version == deal.Version && (x.Status == "PendingConfirmations" || x.Status == "AwaitingReview"),
            Builders<DealCompletion>.Update.Set(x => x.Status, "Cancelled").Inc(x => x.Version, 1)
                .Push(x => x.PendingNotices, Notice(deal.BuyerId == userId ? deal.SellerId : deal.BuyerId, "A deal completion was cancelled", "deal:" + deal.Id)),
            new FindOneAndUpdateOptions<DealCompletion> { ReturnDocument = ReturnDocument.After }, ct)
            ?? throw new InvalidOperationException("The deal changed. Reload and retry.");
    }

    public Task<List<DealCompletion>> MyDealsAsync(string userId, CancellationToken ct) => store.DealCompletions
        .Find(x => x.BuyerId == userId || x.SellerId == userId).SortByDescending(x => x.CreatedAtUtc).Limit(100).ToListAsync(ct);

    public async Task<DealCompletion> ApproveAsync(string dealId, string staffId, string note, string reference, CancellationToken ct)
    {
        RequireStaff(staffId); await EnsureAvailableAsync(ct);
        return await InTransactionAsync(async session =>
        {
            var deal = await store.DealCompletions.Find(session, x => x.Id == dealId).FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            if (deal.Status == "Approved") return deal;
            if (deal.Status != "AwaitingReview" || deal.BuyerConfirmedAtUtc is null || deal.SellerConfirmedAtUtc is null) throw new InvalidOperationException("Both participants must confirm before approval.");
            if (deal.BuyerId == staffId || deal.SellerId == staffId) throw new InvalidOperationException("Staff cannot review a deal they participate in.");
            var attrs = await store.ReferralAttributions.Find(session, x => x.ReferredUserId == deal.BuyerId || x.ReferredUserId == deal.SellerId).ToListAsync(ct);
            if (attrs.Any(x => x.ReferrerUserId == staffId)) throw new InvalidOperationException("Staff cannot approve a deal that could reward them.");
            var now = Now;
            var changed = await store.DealCompletions.FindOneAndUpdateAsync<DealCompletion>(session, x => x.Id == deal.Id && x.Version == deal.Version && x.Status == "AwaitingReview",
                Builders<DealCompletion>.Update.Set(x => x.Status, "Approved").Set(x => x.DecidedAtUtc, now).Set(x => x.DecidedByUserId, staffId)
                    .Set(x => x.ReviewNote, note).Set(x => x.ExternalReference, reference).Inc(x => x.Version, 1)
                    .PushEach(x => x.PendingNotices, new[] { Notice(deal.BuyerId, "Your completed deal was approved", "deal:" + deal.Id), Notice(deal.SellerId, "Your completed deal was approved", "deal:" + deal.Id) }),
                new FindOneAndUpdateOptions<DealCompletion, DealCompletion> { ReturnDocument = ReturnDocument.After }, ct) ?? throw new InvalidOperationException("The deal changed.");
            var sold = await store.Cars.UpdateOneAsync(session, x => x.Id == deal.CarId && !x.IsSold,
                Builders<Car>.Update.Set(x => x.IsSold, true).Set(x => x.SoldAtUtc, now).Set(x => x.ApprovedDealId, deal.Id).Inc(x => x.Version, 1), cancellationToken: ct);
            if (sold.ModifiedCount != 1) throw new InvalidOperationException("This listing already has an approved completion.");
            foreach (var attr in attrs) await TryAwardAsync(session, changed, attr, now, ct);
            await store.RewardAudit.InsertOneAsync(session, Audit(staffId, "ApproveDeal", "DealCompletion", deal.Id!, note, reference, "AwaitingReview", "Approved", now), cancellationToken: ct);
            return changed;
        }, ct);
    }

    public async Task<DealCompletion> RejectAsync(string dealId, string staffId, string note, string reference, CancellationToken ct)
    {
        RequireStaff(staffId); await EnsureAvailableAsync(ct);
        return await InTransactionAsync(async session =>
        {
            var deal = await store.DealCompletions.Find(session, x => x.Id == dealId).FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            if (deal.Status == "Rejected") return deal;
            if (deal.Status != "AwaitingReview" || deal.BuyerId == staffId || deal.SellerId == staffId) throw new InvalidOperationException("This deal cannot be reviewed by this staff account.");
            var now = Now;
            var changed = await store.DealCompletions.FindOneAndUpdateAsync<DealCompletion>(session, x => x.Id == deal.Id && x.Version == deal.Version && x.Status == "AwaitingReview",
                Builders<DealCompletion>.Update.Set(x => x.Status, "Rejected").Set(x => x.DecidedAtUtc, now).Set(x => x.DecidedByUserId, staffId)
                    .Set(x => x.ReviewNote, note).Set(x => x.ExternalReference, reference).Inc(x => x.Version, 1)
                    .PushEach(x => x.PendingNotices, new[] { Notice(deal.BuyerId, "A deal completion was not approved", "deal:" + deal.Id), Notice(deal.SellerId, "A deal completion was not approved", "deal:" + deal.Id) }),
                new FindOneAndUpdateOptions<DealCompletion, DealCompletion> { ReturnDocument = ReturnDocument.After }, ct) ?? throw new InvalidOperationException("The deal changed.");
            await store.RewardAudit.InsertOneAsync(session, Audit(staffId, "RejectDeal", "DealCompletion", deal.Id!, note, reference, "AwaitingReview", "Rejected", now), cancellationToken: ct);
            return changed;
        }, ct);
    }

    public async Task<DealCompletion> ReverseAsync(string dealId, string staffId, string note, string reference, CancellationToken ct)
    {
        RequireStaff(staffId); await EnsureAvailableAsync(ct);
        return await InTransactionAsync(async session =>
        {
            var deal = await store.DealCompletions.Find(session, x => x.Id == dealId).FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            if (deal.Status == "Reversed") return deal;
            if (deal.Status != "Approved" || deal.BuyerId == staffId || deal.SellerId == staffId) throw new InvalidOperationException("This deal cannot be reversed by this staff account.");
            var claims = await store.RewardClaims.Find(session, x => x.DealId == deal.Id && x.Status == "Awarded").ToListAsync(ct);
            if (claims.Any(x => x.ReferrerUserId == staffId || x.ReferredUserId == staffId)) throw new InvalidOperationException("Staff cannot reverse rewards involving their account.");
            foreach (var claim in claims)
            {
                await ChangeBalanceAsync(session, claim.ReferrerUserId, -claim.PointsEach, 0, "RewardReversal", "Referral reward reversed", "DealCompletion", deal.Id!, $"reward-reverse:{claim.Id}:referrer", ct);
                await ChangeBalanceAsync(session, claim.ReferredUserId, -claim.PointsEach, 0, "RewardReversal", "Referral reward reversed", "DealCompletion", deal.Id!, $"reward-reverse:{claim.Id}:referred", ct);
                await store.RewardClaims.UpdateOneAsync(session, x => x.Id == claim.Id && x.Status == "Awarded", Builders<RewardClaim>.Update.Set(x => x.Status, "Reversed").Set(x => x.ReversedAtUtc, Now), cancellationToken: ct);
            }
            var now = Now;
            var changed = await store.DealCompletions.FindOneAndUpdateAsync<DealCompletion>(session, x => x.Id == deal.Id && x.Version == deal.Version && x.Status == "Approved",
                Builders<DealCompletion>.Update.Set(x => x.Status, "Reversed").Set(x => x.ReversedAtUtc, now).Set(x => x.ReviewNote, note).Set(x => x.ExternalReference, reference).Inc(x => x.Version, 1)
                    .PushEach(x => x.PendingNotices, new[] { Notice(deal.BuyerId, "A deal approval and related rewards were reversed", "deal:" + deal.Id), Notice(deal.SellerId, "A deal approval and related rewards were reversed", "deal:" + deal.Id) }),
                new FindOneAndUpdateOptions<DealCompletion, DealCompletion> { ReturnDocument = ReturnDocument.After }, ct) ?? throw new InvalidOperationException("The deal changed.");
            await store.RewardAudit.InsertOneAsync(session, Audit(staffId, "ReverseDeal", "DealCompletion", deal.Id!, note, reference, "Approved", "Reversed", now), cancellationToken: ct);
            return changed;
        }, ct);
    }

    public async Task<(PointsWallet Wallet, List<WalletLedgerEntry> Entries, List<ServiceVoucher> Vouchers, string? NextCursor)>
        WalletAsync(string userId, int skip, string? before, CancellationToken ct)
    {
        const int pageSize = 30;
        var filter = Builders<WalletLedgerEntry>.Filter.Eq(x => x.UserId, userId);
        if (before is not null)
        {
            if (skip != 0 || !ObjectId.TryParse(before, out _))
                throw new ArgumentException("Use either a valid history cursor or an offset.");
            var anchor = await store.WalletLedger.Find(filter & Builders<WalletLedgerEntry>.Filter.Eq(x => x.Id, before))
                .FirstOrDefaultAsync(ct) ?? throw new ArgumentException("Invalid history cursor.");
            var ledger = Builders<WalletLedgerEntry>.Filter;
            filter &= ledger.Lt(x => x.CreatedAtUtc, anchor.CreatedAtUtc) |
                (ledger.Eq(x => x.CreatedAtUtc, anchor.CreatedAtUtc) & ledger.Lt(x => x.Id, anchor.Id));
        }
        var wallet = await store.Wallets.Find(x => x.UserId == userId).FirstOrDefaultAsync(ct) ?? new PointsWallet { UserId = userId };
        var entries = await store.WalletLedger.Find(filter).SortByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip(skip).Limit(pageSize + 1).ToListAsync(ct);
        var nextCursor = entries.Count > pageSize ? entries[pageSize - 1].Id : null;
        if (nextCursor is not null) entries.RemoveAt(pageSize);
        var vouchers = await store.Vouchers.Find(x => x.UserId == userId).SortByDescending(x => x.CreatedAtUtc).Limit(100).ToListAsync(ct);
        return (wallet, entries, vouchers, nextCursor);
    }

    public async Task<ServiceVoucher> RedeemAsync(string userId, string serviceId, string requestKey, CancellationToken ct)
    {
        await EnsureAvailableAsync(ct);
        return await InTransactionAsync(async session =>
        {
            var existing = await store.Vouchers.Find(session, x => x.UserId == userId && x.RequestKey == requestKey).FirstOrDefaultAsync(ct);
            if (existing is not null)
            {
                if (existing.ServiceId != serviceId)
                    throw new InvalidOperationException("This request key was already used for another service.");
                return existing;
            }
            var item = catalog.Catalog.Services.SingleOrDefault(x => x.Id == serviceId && x.Enabled && x.PointCost > 0)
                ?? throw new InvalidOperationException("This service is not available for redemption.");
            var wallet = await store.Wallets.Find(session, x => x.UserId == userId).FirstOrDefaultAsync(ct);
            if (wallet is null || wallet.Balance < item.PointCost)
                throw new InvalidOperationException(wallet is { Balance: < 0 } ? "Recovery balance must be repaid before redemption." : "Not enough spendable points.");
            var voucher = new ServiceVoucher
            {
                Id = ObjectId.GenerateNewId().ToString(), UserId = userId, RequestKey = requestKey, ServiceId = item.Id,
                CatalogVersion = catalog.Catalog.Version, NameSnapshot = item.Name, DescriptionSnapshot = item.Description,
                FulfillmentInstructionsSnapshot = item.FulfillmentInstructions, PointsCost = item.PointCost, CreatedAtUtc = Now
            };
            await ChangeBalanceAsync(session, userId, -item.PointCost, 0, "RedemptionDebit", "Service voucher requested",
                "ServiceVoucher", voucher.Id, $"voucher-redeem:{userId}:{requestKey}", ct);
            await store.Vouchers.InsertOneAsync(session, voucher, cancellationToken: ct);
            return voucher;
        }, ct);
    }

    public async Task<ServiceVoucher> DecideVoucherAsync(string voucherId, string actorId, string decision, string note, bool asStaff, CancellationToken ct)
    {
        if (asStaff) RequireStaff(actorId);
        if (decision is not ("fulfill" or "cancel")) throw new ArgumentException("Invalid voucher decision.");
        await EnsureAvailableAsync(ct);
        return await InTransactionAsync(async session =>
        {
            var voucher = await store.Vouchers.Find(session, x => x.Id == voucherId).FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            if (!asStaff && voucher.UserId != actorId) throw new KeyNotFoundException();
            if (voucher.Status != "Pending")
            {
                if ((decision == "cancel" && voucher.Status == "Cancelled") ||
                    (decision == "fulfill" && voucher.Status == "Fulfilled")) return voucher;
                throw new InvalidOperationException("This voucher can no longer be changed to that state.");
            }
            if (!asStaff && decision == "fulfill") throw new UnauthorizedAccessException();
            var status = decision == "fulfill" ? "Fulfilled" : "Cancelled";
            var now = Now;
            var changed = await store.Vouchers.FindOneAndUpdateAsync<ServiceVoucher>(session, x => x.Id == voucher.Id && x.Status == "Pending",
                Builders<ServiceVoucher>.Update.Set(x => x.Status, status).Set(x => x.DecidedAtUtc, now)
                    .Set(x => x.DecidedByUserId, actorId).Set(x => x.DecisionNote, note)
                    .Push(x => x.PendingNotices, Notice(voucher.UserId, status == "Fulfilled" ? "Your service voucher was fulfilled" : "Your service voucher was cancelled", "voucher:" + voucher.Id)),
                new FindOneAndUpdateOptions<ServiceVoucher, ServiceVoucher> { ReturnDocument = ReturnDocument.After }, ct) ?? throw new InvalidOperationException("The voucher changed.");
            if (status == "Cancelled")
                await ChangeBalanceAsync(session, voucher.UserId, voucher.PointsCost, 0, "Refund", "Cancelled service voucher refund",
                    "ServiceVoucher", voucher.Id!, "voucher-refund:" + voucher.Id, ct);
            if (asStaff) await store.RewardAudit.InsertOneAsync(session, Audit(actorId, status + "Voucher", "ServiceVoucher", voucher.Id!, note, null, "Pending", status, now), cancellationToken: ct);
            return changed;
        }, ct);
    }

    public Task<List<DealCompletion>> StaffDealsAsync(string staffId, string? status, CancellationToken ct)
    {
        RequireStaff(staffId);
        var filter = string.IsNullOrWhiteSpace(status) ? Builders<DealCompletion>.Filter.Empty : Builders<DealCompletion>.Filter.Eq(x => x.Status, status);
        return store.DealCompletions.Find(filter).SortByDescending(x => x.CreatedAtUtc).Limit(200).ToListAsync(ct);
    }

    public Task<List<ServiceVoucher>> StaffVouchersAsync(string staffId, string? status, CancellationToken ct)
    {
        RequireStaff(staffId);
        var filter = string.IsNullOrWhiteSpace(status) ? Builders<ServiceVoucher>.Filter.Empty : Builders<ServiceVoucher>.Filter.Eq(x => x.Status, status);
        return store.Vouchers.Find(filter).SortByDescending(x => x.CreatedAtUtc).Limit(200).ToListAsync(ct);
    }

    private async Task TryAwardAsync(IClientSessionHandle session, DealCompletion deal, ReferralAttribution attr, DateTime now, CancellationToken ct)
    {
        var other = attr.ReferredUserId == deal.BuyerId ? deal.SellerId : deal.BuyerId;
        if (attr.ReferrerUserId == other || attr.ReferrerUserId == attr.ReferredUserId) return;
        var referrer = await store.Users.Find(session, x => x.Id == attr.ReferrerUserId).FirstOrDefaultAsync(ct);
        var referred = await store.Users.Find(session, x => x.Id == attr.ReferredUserId).FirstOrDefaultAsync(ct);
        if (referrer is null || referred is null || SameIdentity(referrer, referred)) return;
        if (await store.RewardClaims.Find(session, x => x.ReferredUserId == referred.Id).AnyAsync(ct)) return;
        if (await store.DealCompletions.Find(session, x => x.Id != deal.Id && x.Status == "Approved" && (x.BuyerId == referred.Id || x.SellerId == referred.Id)).AnyAsync(ct)) return;
        var claim = new RewardClaim { Id = ObjectId.GenerateNewId().ToString(), ReferredUserId = referred.Id!, ReferrerUserId = referrer.Id!, DealId = deal.Id!, PointsEach = RewardPoints, AwardedAtUtc = now };
        await store.RewardClaims.InsertOneAsync(session, claim, cancellationToken: ct);
        await ChangeBalanceAsync(session, referrer.Id!, RewardPoints, RewardPoints, "RewardCredit", "Referral reward", "DealCompletion", deal.Id!, $"reward:{claim.Id}:referrer", ct);
        await ChangeBalanceAsync(session, referred.Id!, RewardPoints, RewardPoints, "RewardCredit", "Referral welcome reward", "DealCompletion", deal.Id!, $"reward:{claim.Id}:referred", ct);
        await store.DealCompletions.UpdateOneAsync(session, x => x.Id == deal.Id,
            Builders<DealCompletion>.Update.PushEach(x => x.PendingNotices, new[] { Notice(referrer.Id!, "You earned 500 referral points", "reward:" + claim.Id), Notice(referred.Id!, "You earned 500 referral points", "reward:" + claim.Id) }), cancellationToken: ct);
    }

    private async Task<PointsWallet> ChangeBalanceAsync(IClientSessionHandle session, string userId, int amount, int earned,
        string type, string reason, string relatedType, string relatedId, string eventKey, CancellationToken ct)
    {
        await store.Wallets.UpdateOneAsync(session, x => x.UserId == userId,
            Builders<PointsWallet>.Update.SetOnInsert(x => x.UserId, userId), new UpdateOptions { IsUpsert = true }, ct);
        var wallet = await store.Wallets.FindOneAndUpdateAsync<PointsWallet>(session, x => x.UserId == userId,
            Builders<PointsWallet>.Update.Inc(x => x.Balance, amount).Inc(x => x.LifetimeEarned, earned).Inc(x => x.Version, 1).Set(x => x.UpdatedAtUtc, Now),
            new FindOneAndUpdateOptions<PointsWallet, PointsWallet> { ReturnDocument = ReturnDocument.After }, ct) ?? throw new InvalidOperationException("Wallet update failed.");
        await store.WalletLedger.InsertOneAsync(session, new WalletLedgerEntry
        {
            EventKey = eventKey, UserId = userId, Type = type, Amount = amount, Reason = reason,
            RelatedType = relatedType, RelatedId = relatedId, BalanceAfter = wallet.Balance, CreatedAtUtc = Now
        }, cancellationToken: ct);
        return wallet;
    }

    private async Task<DealCompletion> ParticipantDeal(string id, string userId, CancellationToken ct)
    {
        if (!ObjectId.TryParse(id, out _)) throw new KeyNotFoundException();
        return await store.DealCompletions.Find(x => x.Id == id && (x.BuyerId == userId || x.SellerId == userId)).FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
    }

    private async Task<(string Car, string Buyer, string Seller)?> ResolveRelationship(string type, string id, CancellationToken ct)
    {
        if (type == "booking")
        {
            var item = await store.Bookings.Find(x => x.Id == id).FirstOrDefaultAsync(ct);
            if (item is null) return null;
            var car = await store.Cars.Find(x => x.Id == item.CarId).FirstOrDefaultAsync(ct);
            return car?.SellerId is null ? null : (item.CarId, item.UserId, car.SellerId);
        }
        if (type == "offer")
        {
            var item = await store.Offers.Find(x => x.Id == id && x.Status == "Accepted").FirstOrDefaultAsync(ct);
            return item is null ? null : (item.CarId, item.BuyerId, item.SellerId);
        }
        if (type == "conversation")
        {
            var item = await store.Conversations.Find(x => x.Id == id).FirstOrDefaultAsync(ct);
            return item is null ? null : (item.CarId, item.BuyerId, item.SellerId);
        }
        throw new ArgumentException("Unsupported source type.");
    }

    private async Task EnsureAvailableAsync(CancellationToken ct)
    {
        await _indexes.Value;
        if (!await TransactionsAvailableAsync(ct)) throw new RewardsUnavailableException("Rewards are temporarily unavailable because the database is not transaction-capable.");
    }

    private async Task<T> InTransactionAsync<T>(Func<IClientSessionHandle, Task<T>> work, CancellationToken ct)
    {
        var options = new TransactionOptions(readConcern: ReadConcern.Snapshot, writeConcern: WriteConcern.WMajority);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var session = await client.StartSessionAsync(cancellationToken: deadline.Token);
                try
                {
                    return await session.WithTransactionAsync((transaction, _) => work(transaction), options, deadline.Token);
                }
                catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey && attempt < 2)
                {
                    await Task.Delay(Random.Shared.Next(25, 76), deadline.Token);
                }
            }
        }
        catch (MongoCommandException error) when (error.Code is 20 or 303)
        {
            _transactionsAvailable = false;
            _capabilityCheckedAt = Now;
            throw new RewardsUnavailableException("Rewards are temporarily unavailable because database transactions are disabled.", error);
        }
        catch (OperationCanceledException error) when (!ct.IsCancellationRequested)
        {
            throw new RewardsUnavailableException("The rewards operation timed out. Refresh your wallet before retrying.", error);
        }
        catch (MongoException error) when (error.HasErrorLabel("TransientTransactionError") || error.HasErrorLabel("UnknownTransactionCommitResult"))
        {
            throw new RewardsUnavailableException("The rewards transaction could not be confirmed. Refresh your wallet before retrying.", error);
        }
    }

    private void RequireStaff(string userId) { if (!staff.IsStaff(userId)) throw new UnauthorizedAccessException(); }
    private static bool SameIdentity(User a, User b) => string.Equals(a.NormalizedEmail, b.NormalizedEmail, StringComparison.Ordinal) ||
        (!string.IsNullOrEmpty(UserService.NormalizePhone(a.Phone)) && UserService.NormalizePhone(a.Phone) == UserService.NormalizePhone(b.Phone));
    private static PendingNotice Notice(string recipient, string title, string key) => new() { RecipientId = recipient, Category = "rewards", Title = title, Url = "/dashboard#rewards", EntityKey = key };
    private static RewardAuditEvent Audit(string actor, string action, string type, string id, string reason, string? reference, string from, string to, DateTime now) =>
        new() { ActorUserId = actor, Action = action, EntityType = type, EntityId = id, Reason = reason, ExternalReference = reference, FromState = from, ToState = to, CreatedAtUtc = now };
    private static string CreateCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Span<byte> bytes = stackalloc byte[10]; RandomNumberGenerator.Fill(bytes);
        return string.Create(10, bytes.ToArray(), static (value, state) => { for (var i = 0; i < value.Length; i++) value[i] = chars[state[i] % chars.Length]; });
    }
}
