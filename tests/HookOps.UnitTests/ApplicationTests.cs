using System.Text.Json;
using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using HookOps.Contracts.Events;
using HookOps.Domain.Events;
using HookOps.Infrastructure;

namespace HookOps.UnitTests;

public sealed class ApplicationTests
{
    [Fact]
    public void DeliveryResult_FactoriesSetExpectedValues()
    {
        var success = DeliveryResult.Success(201); Assert.True(success.Succeeded); Assert.Equal(201, success.StatusCode); Assert.False(success.IsTransient);
        var failure = DeliveryResult.Failure(500, "failed", true); Assert.False(failure.Succeeded); Assert.Equal("failed", failure.Error); Assert.True(failure.IsTransient);
    }
    [Fact]
    public void SystemClock_ReturnsCurrentUtcTime()
    { var before = DateTimeOffset.UtcNow; var actual = new SystemClock().UtcNow; Assert.InRange(actual, before, DateTimeOffset.UtcNow); }
    [Fact]
    public async Task IngestHandler_CreatesEventAndOutbox()
    {
        var repository = new CapturingRepository(); var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        using var json = JsonDocument.Parse("{\"id\":1}");
        var result = await new IngestEventHandler(repository, new FixedClock(now)).HandleAsync(new(" order.created ", json.RootElement), default);
        Assert.Equal("accepted", result.Status); Assert.Equal(result.EventId, repository.Record!.Id);
        Assert.Equal("order.created", repository.Record.EventType); Assert.Equal(now, repository.Envelope!.CreatedAt);
    }
    internal sealed class FixedClock(DateTimeOffset now) : IClock { public DateTimeOffset UtcNow => now; }
    internal sealed class CapturingRepository : IEventRepository
    {
        public EventRecord? Record { get; private set; } public EventEnvelope? Envelope { get; private set; }
        public Task AddWithOutboxAsync(EventRecord record, EventEnvelope envelope, CancellationToken ct) { Record = record; Envelope = envelope; return Task.CompletedTask; }
        public Task<EventRecord?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Record);
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
