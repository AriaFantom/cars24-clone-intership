using backend.Models;
using MongoDB.Driver;

namespace backend.Services;

public sealed class AppointmentService(IMongoDatabase database)
{
    private readonly IMongoCollection<Appointment> _appointments = database.GetCollection<Appointment>("Appointments");

    public async Task<Appointment?> GetByIdAsync(string id, CancellationToken cancellationToken) =>
        await _appointments.Find(appointment => appointment.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<List<Appointment>> GetByUserIdAsync(string userId, CancellationToken cancellationToken) =>
        _appointments.Find(appointment => appointment.UserId == userId).ToListAsync(cancellationToken);

    public Task CreateAsync(Appointment appointment, CancellationToken cancellationToken) =>
        _appointments.InsertOneAsync(appointment, cancellationToken: cancellationToken);
}
