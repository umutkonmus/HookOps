using HookOps.Application.Events;
using HookOps.Infrastructure;
using HookOps.Infrastructure.Redis;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using HookOps.Application.Abstractions;
using HookOps.Domain.Events;
using HookOps.Infrastructure.Delivery;
using HookOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace HookOps.IntegrationTests;

public sealed class RedisTests : IAsyncLifetime
{
    private IConnectionMultiplexer? _redis;
    private RedisEventStream? _stream;
    private RedisIdempotencyStore? _idempotency;
    private HookOpsOptions? _options;

    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("HOOKOPS_TEST_REDIS");
        if (string.IsNullOrWhiteSpace(connection)) return;
        _redis = await ConnectionMultiplexer.ConnectAsync(connection);
        var suffix = Guid.NewGuid().ToString("N");
        _options = new HookOpsOptions
        {
            StreamName = $"test:events:{suffix}", DeadLetterStreamName = $"test:dlq:{suffix}", ConsumerGroup = $"test-group-{suffix}",
            RetryScheduleKey = $"test:retry:schedule:{suffix}", RetryPayloadsKey = $"test:retry:payload:{suffix}"
        };
        _stream = new RedisEventStream(_redis, Options.Create(_options));
        _idempotency = new RedisIdempotencyStore(_redis);
        await _stream.EnsureConsumerGroupAsync(default);
        await _stream.EnsureConsumerGroupAsync(default);
    }

    [Fact]
    public async Task Stream_PublishesReadsAndAcknowledges()
    {
        if (_stream is null) return;
        var envelope = Envelope(); await _stream.PublishAsync(envelope, default);
        var message = Assert.Single(await _stream.ReadAsync("consumer", 10, default)); Assert.Equal(envelope, message.Envelope);
        await _stream.AcknowledgeAsync(message.MessageId, default);
        Assert.Equal(0, (await _redis!.GetDatabase().StreamPendingAsync(_options!.StreamName, _options.ConsumerGroup)).PendingMessageCount);
    }

    [Fact]
    public async Task Retry_MovesOnlyDueMessagesBackToStream()
    {
        if (_stream is null) return;
        var envelope = Envelope() with { RetryCount = 1 }; var now = DateTimeOffset.UtcNow;
        await _stream.ScheduleRetryAsync(envelope, now.AddMinutes(1), "offline", default); await _stream.MoveDueRetriesAsync(now, default);
        Assert.Empty(await _stream.ReadAsync("consumer", 10, default)); await _stream.MoveDueRetriesAsync(now.AddMinutes(2), default);
        Assert.Equal(envelope, Assert.Single(await _stream.ReadAsync("consumer", 10, default)).Envelope);
    }

    [Fact]
    public async Task Retry_DropsScheduleEntryWithMissingPayload()
    {
        if (_stream is null) return;
        var db = _redis!.GetDatabase(); await db.SortedSetAddAsync(_options!.RetryScheduleKey, "missing", 0);
        await _stream.MoveDueRetriesAsync(DateTimeOffset.UtcNow, default);
        Assert.Null(await db.SortedSetScoreAsync(_options.RetryScheduleKey, "missing"));
    }

    [Fact]
    public async Task DeadLetter_PreservesFailureMetadata()
    {
        if (_stream is null) return;
        var envelope = Envelope() with { RetryCount = 4 }; await _stream.MoveToDeadLetterAsync(envelope, "exhausted", "last error", default);
        var fields = Assert.Single(await _redis!.GetDatabase().StreamRangeAsync(_options!.DeadLetterStreamName)).Values.ToDictionary(x => x.Name.ToString(), x => x.Value.ToString());
        Assert.Equal(envelope.EventId.ToString(), fields["eventId"]); Assert.Equal("exhausted", fields["failureReason"]); Assert.Equal("last error", fields["lastError"]);
    }

    [Fact]
    public async Task ClaimStale_RecoversAbandonedPendingMessage()
    {
        if (_stream is null) return;
        await _stream.PublishAsync(Envelope(), default); Assert.Single(await _stream.ReadAsync("crashed-consumer", 1, default));
        await Task.Delay(20); Assert.Single(await _stream.ClaimStaleAsync("healthy-consumer", TimeSpan.FromMilliseconds(1), 10, default));
    }

    [Fact]
    public async Task Idempotency_AcquiresCompletesAndReleasesAtomically()
    {
        if (_idempotency is null) return;
        var id = Guid.NewGuid(); Assert.True(await _idempotency.TryAcquireAsync(id, TimeSpan.FromMinutes(1), default));
        Assert.False(await _idempotency.TryAcquireAsync(id, TimeSpan.FromMinutes(1), default)); Assert.False(await _idempotency.IsCompletedAsync(id, default));
        await _idempotency.MarkCompletedAsync(id, TimeSpan.FromMinutes(1), default); Assert.True(await _idempotency.IsCompletedAsync(id, default));
        await _idempotency.ReleaseAsync(id, default); Assert.True(await _idempotency.TryAcquireAsync(id, TimeSpan.FromMinutes(1), default)); await _idempotency.ReleaseAsync(id, default);
    }

    [Fact]
    public async Task Pipeline_RetriesTransientFailureThenDelivers()
    {
        if (_stream is null || _idempotency is null) return;
        var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z"); var envelope = Envelope();
        await using var db = new HookOpsDbContext(new DbContextOptionsBuilder<HookOpsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var repository = new EventRepository(db); await repository.AddWithOutboxAsync(new EventRecord(envelope.EventId, envelope.EventType, envelope.Payload, now), envelope, default);
        await new OutboxDispatcher(db, _stream, new FixedClock(now), NullLogger<OutboxDispatcher>.Instance).DispatchBatchAsync(10, default);
        var first = Assert.Single(await _stream.ReadAsync("worker", 10, default)); var delivery = new SequencedDelivery(DeliveryResult.Failure(500, "offline", true), DeliveryResult.Success(200));
        await new EventProcessor(_idempotency, delivery, repository, _stream, new RetryPolicy(), new FixedClock(now), NullLogger<EventProcessor>.Instance).ProcessAsync(first, default);
        Assert.Equal(EventStatus.Retrying, (await repository.GetAsync(envelope.EventId, default))!.Status);
        await _stream.MoveDueRetriesAsync(now.AddSeconds(11), default); var retry = Assert.Single(await _stream.ReadAsync("worker", 10, default));
        await new EventProcessor(_idempotency, delivery, repository, _stream, new RetryPolicy(), new FixedClock(now.AddSeconds(11)), NullLogger<EventProcessor>.Instance).ProcessAsync(retry, default);
        var delivered = await repository.GetAsync(envelope.EventId, default); Assert.Equal(EventStatus.Delivered, delivered!.Status); Assert.Equal(2, delivered.DeliveryAttempts.Count);
    }

    public async Task DisposeAsync()
    {
        if (_redis is null || _options is null) return;
        await _redis.GetDatabase().KeyDeleteAsync([_options.StreamName, _options.DeadLetterStreamName, _options.RetryScheduleKey, _options.RetryPayloadsKey]);
        await _redis.CloseAsync(); _redis.Dispose();
    }

    private static EventEnvelope Envelope() => new(Guid.NewGuid(), "test.event", "{\"id\":1}", DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
    private sealed class FixedClock(DateTimeOffset now) : IClock { public DateTimeOffset UtcNow => now; }
    private sealed class SequencedDelivery(params DeliveryResult[] results) : IWebhookDeliveryClient
    {
        private int _index;
        public Task<DeliveryResult> DeliverAsync(EventEnvelope envelope, CancellationToken ct) => Task.FromResult(results[_index++]);
    }
}
