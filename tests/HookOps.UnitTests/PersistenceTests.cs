using HookOps.Application.Events;
using HookOps.Domain.Events;
using HookOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using HookOps.Application.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using HookOps.Infrastructure.Delivery;

namespace HookOps.UnitTests;

public sealed class PersistenceTests
{
    private static HookOpsDbContext CreateDb() => new(new DbContextOptionsBuilder<HookOpsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    [Fact]
    public async Task Repository_PersistsEventAndOutboxTogether()
    {
        await using var db = CreateDb(); var repository = new EventRepository(db); var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await repository.AddWithOutboxAsync(new EventRecord(id, "test", "{}", now), new EventEnvelope(id, "test", "{}", now), default);
        Assert.NotNull(await repository.GetAsync(id, default)); Assert.Equal(id, (await db.OutboxMessages.SingleAsync()).Id);
    }
    [Fact]
    public async Task Repository_SaveChanges_PersistsTransitions()
    {
        await using var db = CreateDb(); var repository = new EventRepository(db); var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await repository.AddWithOutboxAsync(new EventRecord(id, "test", "{}", now), new EventEnvelope(id, "test", "{}", now), default);
        var record = await repository.GetAsync(id, default); record!.MarkDelivered(now); await repository.SaveChangesAsync(default);
        Assert.Equal(EventStatus.Delivered, (await repository.GetAsync(id, default))!.Status);
    }
    [Fact]
    public async Task ApiKeyService_ValidatesOnlyActiveHashedKeys()
    {
        await using var db = CreateDb(); var key = new ApiKey(Guid.NewGuid(), "test", ApiKeyService.Hash("secret"), DateTimeOffset.UtcNow);
        db.ApiKeys.Add(key); await db.SaveChangesAsync(); var service = new ApiKeyService(db);
        Assert.True(await service.IsValidAsync("secret", default)); Assert.False(await service.IsValidAsync("wrong", default)); Assert.False(await service.IsValidAsync("", default)); Assert.False(await service.IsValidAsync("  ", default));
        key.Revoke(); await db.SaveChangesAsync(); Assert.False(await service.IsValidAsync("secret", default));
    }
    [Fact]
    public void ApiKeyHash_IsDeterministicAndNonPlaintext()
    { Assert.Equal(ApiKeyService.Hash("a"), ApiKeyService.Hash("a")); Assert.NotEqual("a", ApiKeyService.Hash("a")); }
    [Fact]
    public async Task OutboxDispatcher_PublishesAndMarksMessage()
    {
        await using var db = CreateDb(); var repository = new EventRepository(db); var stream = new StreamStub(); var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await repository.AddWithOutboxAsync(new EventRecord(id, "test", "{}", now), new EventEnvelope(id, "test", "{}", now), default);
        var count = await new OutboxDispatcher(db, stream, new ApplicationTests.FixedClock(now.AddSeconds(1)), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default);
        Assert.Equal(1, count); Assert.Equal(id, stream.Published!.EventId); Assert.NotNull((await db.OutboxMessages.SingleAsync()).PublishedAt);
        Assert.Equal(0, await new OutboxDispatcher(db, stream, new ApplicationTests.FixedClock(now), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default));
    }
    [Fact]
    public async Task WebhookRouteProvider_PrefersExactThenFallbackAndIgnoresDisabled()
    {
        await using var db = CreateDb(); var fallback = new WebhookRoute(Guid.NewGuid(), "*", "https://fallback", DateTimeOffset.UtcNow); var exact = new WebhookRoute(Guid.NewGuid(), "payment.completed", "https://exact", DateTimeOffset.UtcNow);
        db.WebhookRoutes.AddRange(fallback, exact); await db.SaveChangesAsync(); var provider = new WebhookRouteProvider(db);
        Assert.Equal("https://exact", await provider.ResolveUrlAsync("payment.completed", default)); Assert.Equal("https://fallback", await provider.ResolveUrlAsync("other", default));
        exact.Disable(); fallback.Disable(); await db.SaveChangesAsync(); Assert.Null(await provider.ResolveUrlAsync("payment.completed", default));
    }
    [Fact]
    public async Task OutboxDispatcher_RecordsPublishFailureAndContinues()
    {
        await using var db = CreateDb(); var repository = new EventRepository(db); var stream = new StreamStub { Throw = true }; var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await repository.AddWithOutboxAsync(new EventRecord(id, "test", "{}", now), new EventEnvelope(id, "test", "{}", now), default);
        await new OutboxDispatcher(db, stream, new ApplicationTests.FixedClock(now), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default);
        var message = await db.OutboxMessages.SingleAsync(); Assert.Null(message.PublishedAt); Assert.Equal(1, message.PublishAttempts); Assert.Contains("redis", message.LastError!); Assert.Equal(now.AddSeconds(2), message.NextAttemptAt);
        stream.Throw = false; Assert.Equal(0, await new OutboxDispatcher(db, stream, new ApplicationTests.FixedClock(now.AddSeconds(1)), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default));
        Assert.Equal(1, await new OutboxDispatcher(db, stream, new ApplicationTests.FixedClock(now.AddSeconds(3)), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default));
    }
    [Fact]
    public async Task OutboxDispatcher_RecordsInvalidPayload()
    {
        await using var db = CreateDb(); db.OutboxMessages.Add(new OutboxMessage(Guid.NewGuid(), "null", DateTimeOffset.UtcNow)); await db.SaveChangesAsync();
        await new OutboxDispatcher(db, new StreamStub(), new ApplicationTests.FixedClock(DateTimeOffset.UtcNow), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default);
        Assert.Contains("Invalid outbox payload", (await db.OutboxMessages.SingleAsync()).LastError!);
    }
    private sealed class StreamStub : IEventStream
    {
        public EventEnvelope? Published; public bool Throw;
        public Task PublishAsync(EventEnvelope envelope, CancellationToken ct) { if (Throw) throw new InvalidOperationException("redis unavailable"); Published = envelope; return Task.CompletedTask; }
        public Task EnsureConsumerGroupAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<StreamEvent>> ReadAsync(string consumer, int count, CancellationToken ct) => Task.FromResult<IReadOnlyList<StreamEvent>>([]);
        public Task<IReadOnlyList<StreamEvent>> ClaimStaleAsync(string consumer, TimeSpan idle, int count, CancellationToken ct) => Task.FromResult<IReadOnlyList<StreamEvent>>([]);
        public Task AcknowledgeAsync(string id, CancellationToken ct) => Task.CompletedTask;
        public Task ScheduleRetryAsync(EventEnvelope envelope, DateTimeOffset dueAt, string error, CancellationToken ct) => Task.CompletedTask;
        public Task MoveDueRetriesAsync(DateTimeOffset now, CancellationToken ct) => Task.CompletedTask;
        public Task MoveToDeadLetterAsync(EventEnvelope envelope, string reason, string error, CancellationToken ct) => Task.CompletedTask;
    }
}
