using backend.Models;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;

namespace backend.Services;

public sealed class MarketplaceStore(IMongoDatabase database)
{
    public IMongoCollection<Car> Cars { get; } = database.GetCollection<Car>("Cars");
    public IMongoCollection<Appointment> Appointments { get; } = database.GetCollection<Appointment>("Appointments");
    public IMongoCollection<Offer> Offers { get; } = database.GetCollection<Offer>("Offers");
    public IMongoCollection<SavedCar> SavedCars { get; } = database.GetCollection<SavedCar>("SavedCars");
    public IMongoCollection<Conversation> Conversations { get; } = database.GetCollection<Conversation>("Conversations");
    public IMongoCollection<ChatMessage> Messages { get; } = database.GetCollection<ChatMessage>("Messages");
    public IMongoCollection<NotificationRecord> Notifications { get; } = database.GetCollection<NotificationRecord>("Notifications");
    public IMongoCollection<NotificationPreferences> Preferences { get; } = database.GetCollection<NotificationPreferences>("NotificationPreferences");
    public IMongoCollection<PushDevice> Devices { get; } = database.GetCollection<PushDevice>("PushDevices");
    public IMongoCollection<PushDelivery> Deliveries { get; } = database.GetCollection<PushDelivery>("PushDeliveries");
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
    }
}
