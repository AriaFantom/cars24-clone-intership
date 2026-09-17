using backend.Models;
using MongoDB.Driver;

namespace backend.Services;

public sealed class BookingService(IMongoDatabase database)
{
    private readonly IMongoCollection<Booking> _bookings = database.GetCollection<Booking>("Bookings");

    public async Task<Booking?> GetByIdAsync(string id, CancellationToken cancellationToken) =>
        await _bookings.Find(booking => booking.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<List<Booking>> GetByUserIdAsync(string userId, CancellationToken cancellationToken) =>
        _bookings.Find(booking => booking.UserId == userId).ToListAsync(cancellationToken);

    public Task CreateAsync(Booking booking, CancellationToken cancellationToken) =>
        _bookings.InsertOneAsync(booking, cancellationToken: cancellationToken);
}
