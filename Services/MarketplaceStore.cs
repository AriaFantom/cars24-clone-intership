using backend.Models;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;

namespace backend.Services;

public sealed class MarketplaceStore(IMongoDatabase database)
{
    public IMongoDatabase Database { get; } = database;
    public IMongoCollection<User> Users { get; } = database.GetCollection<User>("Users");
    public IMongoCollection<Car> Cars { get; } = database.GetCollection<Car>("Cars");
    public IMongoCollection<Booking> Bookings { get; } = database.GetCollection<Booking>("Bookings");
    public IMongoCollection<Appointment> Appointments { get; } = database.GetCollection<Appointment>("Appointments");
    public IMongoCollection<Offer> Offers { get; } = database.GetCollection<Offer>("Offers");
    public IMongoCollection<SavedCar> SavedCars { get; } = database.GetCollection<SavedCar>("SavedCars");
    public IMongoCollection<Conversation> Conversations { get; } = database.GetCollection<Conversation>("Conversations");
    public IMongoCollection<ChatMessage> Messages { get; } = database.GetCollection<ChatMessage>("Messages");
    public IMongoCollection<NotificationRecord> Notifications { get; } = database.GetCollection<NotificationRecord>("Notifications");
    public IMongoCollection<NotificationPreferences> Preferences { get; } = database.GetCollection<NotificationPreferences>("NotificationPreferences");
    public IMongoCollection<PushDevice> Devices { get; } = database.GetCollection<PushDevice>("PushDevices");
    public IMongoCollection<PushDelivery> Deliveries { get; } = database.GetCollection<PushDelivery>("PushDeliveries");
    public IMongoCollection<ReferralAttribution> ReferralAttributions { get; } = database.GetCollection<ReferralAttribution>("ReferralAttributions");
    public IMongoCollection<DealCompletion> DealCompletions { get; } = database.GetCollection<DealCompletion>("DealCompletions");
    public IMongoCollection<RewardClaim> RewardClaims { get; } = database.GetCollection<RewardClaim>("RewardClaims");
    public IMongoCollection<PointsWallet> Wallets { get; } = database.GetCollection<PointsWallet>("PointsWallets");
    public IMongoCollection<WalletLedgerEntry> WalletLedger { get; } = database.GetCollection<WalletLedgerEntry>("WalletLedger");
    public IMongoCollection<ServiceVoucher> Vouchers { get; } = database.GetCollection<ServiceVoucher>("ServiceVouchers");
    public IMongoCollection<RewardAuditEvent> RewardAudit { get; } = database.GetCollection<RewardAuditEvent>("RewardAudit");
    public IGridFSBucket<ObjectId> Files { get; } = new GridFSBucket<ObjectId>(database);
    public IMongoCollection<BsonDocument> FileMetadata { get; } = database.GetCollection<BsonDocument>("fs.files");

    public async Task EnsureIndexesAsync(CancellationToken ct)
    {
        await SavedCars.Indexes.CreateOneAsync(new CreateIndexModel<SavedCar>(
            Builders<SavedCar>.IndexKeys.Ascending(x => x.UserId).Ascending(x => x.CarId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await SavedCars.Indexes.CreateOneAsync(new CreateIndexModel<SavedCar>(
            Builders<SavedCar>.IndexKeys.Ascending(x => x.CarId)), cancellationToken: ct);
        await Offers.Indexes.CreateOneAsync(new CreateIndexModel<Offer>(
            Builders<Offer>.IndexKeys.Ascending(x => x.CarId).Ascending(x => x.BuyerId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await Conversations.Indexes.CreateOneAsync(new CreateIndexModel<Conversation>(
            Builders<Conversation>.IndexKeys.Ascending(x => x.CarId).Ascending(x => x.BuyerId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await Messages.Indexes.CreateOneAsync(new CreateIndexModel<ChatMessage>(
            Builders<ChatMessage>.IndexKeys.Ascending(x => x.ConversationId).Ascending(x => x.ClientMessageId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await Notifications.Indexes.CreateOneAsync(new CreateIndexModel<NotificationRecord>(
            Builders<NotificationRecord>.IndexKeys.Ascending(x => x.EventId).Ascending(x => x.UserId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await Deliveries.Indexes.CreateOneAsync(new CreateIndexModel<PushDelivery>(
            Builders<PushDelivery>.IndexKeys.Ascending(x => x.NotificationId).Ascending(x => x.InstallationId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await Notifications.Indexes.CreateOneAsync(new CreateIndexModel<NotificationRecord>(
            Builders<NotificationRecord>.IndexKeys.Ascending(x => x.UserId).Descending(x => x.CreatedAtUtc)),
            cancellationToken: ct);
        await Notifications.Indexes.CreateOneAsync(new CreateIndexModel<NotificationRecord>(
            Builders<NotificationRecord>.IndexKeys.Ascending(x => x.UserId)
                .Ascending(x => x.InAppEnabled).Ascending(x => x.ReadAtUtc)), cancellationToken: ct);
        await Messages.Indexes.CreateOneAsync(new CreateIndexModel<ChatMessage>(
            Builders<ChatMessage>.IndexKeys.Ascending(x => x.ConversationId).Descending(x => x.CreatedAtUtc)),
            cancellationToken: ct);
        await Messages.Indexes.CreateOneAsync(new CreateIndexModel<ChatMessage>(
            Builders<ChatMessage>.IndexKeys.Ascending(x => x.RecipientId)
                .Ascending(x => x.ReadAtUtc)), cancellationToken: ct);
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<User>(
            Builders<User>.IndexKeys.Ascending(x => x.ReferralCode),
            new CreateIndexOptions<User>
            {
                Unique = true,
                PartialFilterExpression = Builders<User>.Filter.Type(x => x.ReferralCode, BsonType.String)
            }), cancellationToken: ct);
        await ReferralAttributions.Indexes.CreateOneAsync(new CreateIndexModel<ReferralAttribution>(
            Builders<ReferralAttribution>.IndexKeys.Ascending(x => x.ReferredUserId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await DealCompletions.Indexes.CreateOneAsync(new CreateIndexModel<DealCompletion>(
            Builders<DealCompletion>.IndexKeys.Ascending(x => x.SourceType).Ascending(x => x.SourceId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await DealCompletions.Indexes.CreateOneAsync(new CreateIndexModel<DealCompletion>(
            Builders<DealCompletion>.IndexKeys.Ascending(x => x.CarId),
            new CreateIndexOptions<DealCompletion>
            {
                Unique = true,
                PartialFilterExpression = Builders<DealCompletion>.Filter.In(x => x.Status,
                    ["PendingConfirmations", "AwaitingReview", "Approved", "Reversed"])
            }), cancellationToken: ct);
        await RewardClaims.Indexes.CreateOneAsync(new CreateIndexModel<RewardClaim>(
            Builders<RewardClaim>.IndexKeys.Ascending(x => x.ReferredUserId),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await WalletLedger.Indexes.CreateOneAsync(new CreateIndexModel<WalletLedgerEntry>(
            Builders<WalletLedgerEntry>.IndexKeys.Ascending(x => x.EventKey),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await WalletLedger.Indexes.CreateOneAsync(new CreateIndexModel<WalletLedgerEntry>(
            Builders<WalletLedgerEntry>.IndexKeys.Ascending(x => x.UserId).Descending(x => x.CreatedAtUtc)), cancellationToken: ct);
        await Vouchers.Indexes.CreateOneAsync(new CreateIndexModel<ServiceVoucher>(
            Builders<ServiceVoucher>.IndexKeys.Ascending(x => x.UserId).Ascending(x => x.RequestKey),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);
        await DealCompletions.Indexes.CreateOneAsync(new CreateIndexModel<DealCompletion>(
            Builders<DealCompletion>.IndexKeys.Ascending(x => x.Status).Descending(x => x.CreatedAtUtc)), cancellationToken: ct);
        await Vouchers.Indexes.CreateOneAsync(new CreateIndexModel<ServiceVoucher>(
            Builders<ServiceVoucher>.IndexKeys.Ascending(x => x.Status).Descending(x => x.CreatedAtUtc)), cancellationToken: ct);
    }
}
