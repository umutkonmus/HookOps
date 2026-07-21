using HookOps.Application.Abstractions;
using HookOps.Domain.Events;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using HookOps.Application.Events;

namespace HookOps.Infrastructure.Persistence;

public sealed class EventRepository(HookOpsDbContext dbContext) : IEventRepository
{
    public async Task AddWithOutboxAsync(EventRecord record, EventEnvelope envelope, CancellationToken ct)
    {
        await dbContext.Events.AddAsync(record, ct);
        await dbContext.OutboxMessages.AddAsync(new OutboxMessage(record.Id, JsonSerializer.Serialize(envelope), envelope.CreatedAt), ct);
        await dbContext.SaveChangesAsync(ct);
    }
    public Task<EventRecord?> GetAsync(Guid id, CancellationToken ct) =>
        dbContext.Events.Include(x => x.DeliveryAttempts).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task SaveChangesAsync(CancellationToken ct) => dbContext.SaveChangesAsync(ct);
}
