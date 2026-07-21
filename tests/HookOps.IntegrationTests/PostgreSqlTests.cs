using HookOps.Application.Events;
using HookOps.Domain.Events;
using HookOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HookOps.IntegrationTests;

public sealed class PostgreSqlTests
{
    [Fact]
    public async Task MigrationsAndRepository_WorkAgainstPostgreSql()
    {
        var connection = Environment.GetEnvironmentVariable("HOOKOPS_TEST_POSTGRES"); if (string.IsNullOrWhiteSpace(connection)) return;
        var options = new DbContextOptionsBuilder<HookOpsDbContext>().UseNpgsql(connection).Options;
        await using var db = new HookOpsDbContext(options); await db.Database.MigrateAsync();
        var repository = new EventRepository(db); var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await repository.AddWithOutboxAsync(new EventRecord(id, "integration.event", "{\"id\":1}", now), new EventEnvelope(id, "integration.event", "{\"id\":1}", now), default);
        var record = await repository.GetAsync(id, default); Assert.NotNull(record); Assert.Equal(EventStatus.Accepted, record.Status);
        Assert.Equal(id, (await db.OutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id)).Id);
    }
}
