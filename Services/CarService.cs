using backend.Models;
using MongoDB.Driver;

namespace backend.Services;

public sealed class CarService(IMongoDatabase database)
{
    private readonly IMongoCollection<Car> _cars = database.GetCollection<Car>("Cars");

    public Task<List<Car>> GetAllAsync(CancellationToken cancellationToken) =>
        _cars.Find(Builders<Car>.Filter.Empty).ToListAsync(cancellationToken);

    public Task<List<Car>> GetBySellerAsync(string sellerId, CancellationToken cancellationToken) =>
        _cars.Find(car => car.SellerId == sellerId).ToListAsync(cancellationToken);

    public async Task<Car?> GetByIdAsync(string id, CancellationToken cancellationToken) =>
        await _cars.Find(car => car.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task CreateAsync(Car car, CancellationToken cancellationToken) =>
        _cars.InsertOneAsync(car, cancellationToken: cancellationToken);
}
