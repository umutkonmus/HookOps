using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using HookOps.Domain.Events;
using HookOps.Infrastructure.Delivery;
using Microsoft.Extensions.Logging.Abstractions;

namespace HookOps.UnitTests;

public sealed class EventProcessorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
    private static (EventProcessor Processor, Fakes Fakes, StreamEvent Message) Create(DeliveryResult? result = null, int retry = 0, EventRecord? record = null)
    {
        var id = record?.Id ?? Guid.NewGuid(); var envelope = new EventEnvelope(id, "test", "{}", Now, retry);
        var fakes = new Fakes { Record = record ?? new EventRecord(id, "test", "{}", Now), Result = result ?? DeliveryResult.Success(200) };
        var processor = new EventProcessor(fakes, fakes, fakes, fakes, new RetryPolicy(), new ApplicationTests.FixedClock(Now), NullLogger<EventProcessor>.Instance);
        return (processor, fakes, new StreamEvent("1-0", envelope));
    }
    [Fact]
    public async Task Success_PersistsCompletesAndAcknowledges()
    {
        var (processor, fakes, message) = Create(); await processor.ProcessAsync(message, default);
        Assert.Equal(EventStatus.Delivered, fakes.Record!.Status); Assert.True(fakes.Saved); Assert.True(fakes.Completed); Assert.True(fakes.Acknowledged);
        Assert.Single(fakes.Record.DeliveryAttempts); Assert.Equal(200, fakes.Record.DeliveryAttempts[0].StatusCode);
    }
    [Fact]
    public async Task CompletedDuplicate_IsAcknowledgedWithoutDelivery()
    {
        var (_, fakes, _) = Create(); fakes.Acquire = false; fakes.Completed = true;
        var id = fakes.Record!.Id; var processor = new EventProcessor(fakes, fakes, fakes, fakes, new RetryPolicy(), new ApplicationTests.FixedClock(Now), NullLogger<EventProcessor>.Instance);
        await processor.ProcessAsync(new("1", new(id, "test", "{}", Now)), default);
        Assert.True(fakes.Acknowledged); Assert.Equal(0, fakes.Deliveries);
    }
    [Fact]
    public async Task InFlightDuplicate_RemainsPending()
    {
        var (processor, fakes, message) = Create(); fakes.Acquire = false;
        await processor.ProcessAsync(message, default); Assert.False(fakes.Acknowledged); Assert.Equal(0, fakes.Deliveries);
    }
    [Fact]
    public async Task MissingRecord_GoesToDeadLetter()
    {
        var (processor, fakes, message) = Create(); fakes.Record = null;
        await processor.ProcessAsync(message, default); Assert.True(fakes.DeadLettered); Assert.True(fakes.Completed); Assert.True(fakes.Acknowledged);
    }
    [Fact]
    public async Task AlreadyDelivered_IsCompletedAndAcknowledged()
    {
        var record = new EventRecord(Guid.NewGuid(), "test", "{}", Now); record.MarkDelivered(Now);
        var (processor, fakes, message) = Create(record: record); await processor.ProcessAsync(message, default);
        Assert.True(fakes.Completed); Assert.True(fakes.Acknowledged); Assert.Equal(0, fakes.Deliveries);
    }
    [Fact]
    public async Task TransientFailure_IsScheduledAndSourceAcknowledged()
    {
        var (processor, fakes, message) = Create(DeliveryResult.Failure(500, "failure", true)); await processor.ProcessAsync(message, default);
        Assert.Equal(EventStatus.Retrying, fakes.Record!.Status); Assert.True(fakes.Scheduled); Assert.Equal(1, fakes.ScheduledEnvelope!.RetryCount);
        Assert.Equal(Now.AddSeconds(10), fakes.DueAt); Assert.True(fakes.Released); Assert.True(fakes.Acknowledged);
    }
    [Fact]
    public async Task ReprocessedSourceMessage_UsesNextPersistentAttemptNumber()
    {
        var record = new EventRecord(Guid.NewGuid(), "test", "{}", Now); var existing = new DeliveryAttempt(record.Id, 1, Now); existing.Complete(false, 500, "failed", Now); record.DeliveryAttempts.Add(existing);
        var (processor, fakes, message) = Create(DeliveryResult.Success(200), record: record); await processor.ProcessAsync(message, default);
        Assert.Equal(2, fakes.Record!.DeliveryAttempts.Last().AttemptNumber);
    }
    [Theory] [InlineData(false, 0, "Permanent webhook failure")] [InlineData(true, 4, "Retry limit exhausted")]
    public async Task PermanentOrExhaustedFailure_GoesToDeadLetter(bool transient, int retry, string reason)
    {
        var (processor, fakes, message) = Create(DeliveryResult.Failure(400, "failure", transient), retry);
        await processor.ProcessAsync(message, default); Assert.True(fakes.DeadLettered); Assert.Equal(reason, fakes.DeadLetterReason);
        Assert.Equal(EventStatus.DeadLettered, fakes.Record!.Status); Assert.True(fakes.Acknowledged);
    }
    [Fact]
    public async Task UnexpectedFailure_ReleasesLeaseAndRethrows()
    {
        var (processor, fakes, message) = Create(); fakes.ThrowOnDelivery = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => processor.ProcessAsync(message, default)); Assert.True(fakes.Released);
    }

    private sealed class Fakes : IIdempotencyStore, IWebhookDeliveryClient, IEventRepository, IEventStream
    {
        public EventRecord? Record; public DeliveryResult Result = null!; public bool Acquire = true; public bool Completed; public bool Released;
        public bool Acknowledged; public bool DeadLettered; public string? DeadLetterReason; public bool Scheduled; public EventEnvelope? ScheduledEnvelope; public DateTimeOffset DueAt;
        public bool Saved; public int Deliveries; public bool ThrowOnDelivery;
        public Task<bool> TryAcquireAsync(Guid id, TimeSpan lease, CancellationToken ct) => Task.FromResult(Acquire);
        public Task<bool> IsCompletedAsync(Guid id, CancellationToken ct) => Task.FromResult(Completed);
        public Task MarkCompletedAsync(Guid id, TimeSpan retention, CancellationToken ct) { Completed = true; return Task.CompletedTask; }
        public Task ReleaseAsync(Guid id, CancellationToken ct) { Released = true; return Task.CompletedTask; }
        public Task<DeliveryResult> DeliverAsync(EventEnvelope envelope, CancellationToken ct) { Deliveries++; if (ThrowOnDelivery) throw new InvalidOperationException("boom"); return Task.FromResult(Result); }
        public Task AddWithOutboxAsync(EventRecord record, EventEnvelope envelope, CancellationToken ct) => Task.CompletedTask;
        public Task<EventRecord?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Record);
        public Task SaveChangesAsync(CancellationToken ct) { Saved = true; return Task.CompletedTask; }
        public Task PublishAsync(EventEnvelope envelope, CancellationToken ct) => Task.CompletedTask;
        public Task EnsureConsumerGroupAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<StreamEvent>> ReadAsync(string consumer, int count, CancellationToken ct) => Task.FromResult<IReadOnlyList<StreamEvent>>([]);
        public Task<IReadOnlyList<StreamEvent>> ClaimStaleAsync(string consumer, TimeSpan minimumIdleTime, int count, CancellationToken ct) => Task.FromResult<IReadOnlyList<StreamEvent>>([]);
        public Task AcknowledgeAsync(string id, CancellationToken ct) { Acknowledged = true; return Task.CompletedTask; }
        public Task ScheduleRetryAsync(EventEnvelope envelope, DateTimeOffset dueAt, string error, CancellationToken ct) { Scheduled = true; ScheduledEnvelope = envelope; DueAt = dueAt; return Task.CompletedTask; }
        public Task MoveDueRetriesAsync(DateTimeOffset now, CancellationToken ct) => Task.CompletedTask;
        public Task MoveToDeadLetterAsync(EventEnvelope envelope, string reason, string lastError, CancellationToken ct) { DeadLettered = true; DeadLetterReason = reason; return Task.CompletedTask; }
    }
}
