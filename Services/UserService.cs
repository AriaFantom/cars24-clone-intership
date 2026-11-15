using backend.Models;
using MongoDB.Driver;

namespace backend.Services;

public sealed class UserService
{
    private readonly IMongoCollection<User> _users;
    private readonly Lazy<Task> _ensureEmailIndex;

    public UserService(IMongoDatabase database)
    {
        _users = database.GetCollection<User>("Users");
        _ensureEmailIndex = new Lazy<Task>(() => _users.Indexes.CreateOneAsync(
            new CreateIndexModel<User>(
                Builders<User>.IndexKeys.Ascending(user => user.NormalizedEmail),
                new CreateIndexOptions { Unique = true })));
    }

    public async Task<User?> GetByIdAsync(string id, CancellationToken cancellationToken) =>
        await _users.Find(user => user.Id == id).FirstOrDefaultAsync(cancellationToken);

    public async Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken) =>
        await _users.Find(user => user.NormalizedEmail == NormalizeEmail(email)).FirstOrDefaultAsync(cancellationToken);

    public async Task CreateAsync(User user, CancellationToken cancellationToken)
    {
        await _ensureEmailIndex.Value;
        await _users.InsertOneAsync(user, cancellationToken: cancellationToken);
    }

    public async Task<User?> GetByReferralCodeAsync(string code, CancellationToken cancellationToken) =>
        await _users.Find(user => user.ReferralCode == NormalizeReferralCode(code)).FirstOrDefaultAsync(cancellationToken);

    public Task EnsureIndexesAsync() => _ensureEmailIndex.Value;

    public IMongoCollection<User> Collection => _users;

    public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();
    public static string NormalizePhone(string phone) => string.Concat(phone.Where(char.IsDigit));
    public static string NormalizeReferralCode(string code) => code.Trim().ToUpperInvariant();
}
