using System.Text.Json;
using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HookOps.Infrastructure.Redis;

public sealed class RedisEventStream(IConnectionMultiplexer redis, IOptions<HookOpsOptions> options) : IEventStream
{
    private readonly IDatabase _db = redis.GetDatabase();
    private readonly HookOpsOptions _options = options.Value;
    public Task PublishAsync(EventEnvelope value, CancellationToken ct) => AddAsync(_options.StreamName, value, ct);
    public async Task EnsureConsumerGroupAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try { await _db.StreamCreateConsumerGroupAsync(_options.StreamName, _options.ConsumerGroup, "0-0", true); }
        catch (RedisServerException ex) when (ex.Message.Contains("BUSYGROUP", StringComparison.Ordinal)) { }
    }
    public async Task<IReadOnlyList<StreamEvent>> ReadAsync(string consumer, int count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entries = await _db.StreamReadGroupAsync(_options.StreamName, _options.ConsumerGroup, consumer, ">", count);
        return entries.Select(entry => new StreamEvent(entry.Id.ToString(), Parse(entry.Values))).ToArray();
    }
    public async Task<IReadOnlyList<StreamEvent>> ClaimStaleAsync(string consumer, TimeSpan minimumIdleTime, int count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await _db.StreamAutoClaimAsync(_options.StreamName, _options.ConsumerGroup, consumer,
            (long)minimumIdleTime.TotalMilliseconds, "0-0", count);
        return result.ClaimedEntries.Select(entry => new StreamEvent(entry.Id.ToString(), Parse(entry.Values))).ToArray();
    }
    public Task AcknowledgeAsync(string id, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return _db.StreamAcknowledgeAsync(_options.StreamName, _options.ConsumerGroup, id); }
    public async Task ScheduleRetryAsync(EventEnvelope value, DateTimeOffset dueAt, string error, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var json = JsonSerializer.Serialize(value);
        var transaction = _db.CreateTransaction();
        _ = transaction.HashSetAsync(_options.RetryPayloadsKey, value.EventId.ToString("N"), json);
        _ = transaction.SortedSetAddAsync(_options.RetryScheduleKey, value.EventId.ToString("N"), dueAt.ToUnixTimeMilliseconds());
        if (!await transaction.ExecuteAsync()) throw new RedisException("Could not atomically schedule retry.");
    }
    public async Task MoveDueRetriesAsync(DateTimeOffset now, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var due = await _db.SortedSetRangeByScoreAsync(_options.RetryScheduleKey, stop: now.ToUnixTimeMilliseconds(), take: 100);
        foreach (var id in due)
        {
            ct.ThrowIfCancellationRequested();
            var json = await _db.HashGetAsync(_options.RetryPayloadsKey, id);
            if (!json.HasValue) { await _db.SortedSetRemoveAsync(_options.RetryScheduleKey, id); continue; }
            var envelope = JsonSerializer.Deserialize<EventEnvelope>(json.ToString()) ?? throw new JsonException("Invalid retry envelope.");
            await AddAsync(_options.StreamName, envelope, ct);
            var transaction = _db.CreateTransaction();
            transaction.AddCondition(Condition.SortedSetContains(_options.RetryScheduleKey, id));
            _ = transaction.SortedSetRemoveAsync(_options.RetryScheduleKey, id);
            _ = transaction.HashDeleteAsync(_options.RetryPayloadsKey, id);
            await transaction.ExecuteAsync();
        }
    }
    public Task MoveToDeadLetterAsync(EventEnvelope value, string reason, string error, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return _db.StreamAddAsync(_options.DeadLetterStreamName,
        [new("eventId", value.EventId.ToString()), new("eventType", value.EventType), new("payload", value.Payload),
         new("createdAt", value.CreatedAt.ToString("O")), new("retryCount", value.RetryCount),
         new("failureReason", reason), new("lastError", error), new("deadLetteredAt", DateTimeOffset.UtcNow.ToString("O"))]);
    }
    private Task AddAsync(string stream, EventEnvelope value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return _db.StreamAddAsync(stream,
        [new("eventId", value.EventId.ToString()), new("eventType", value.EventType), new("payload", value.Payload),
         new("createdAt", value.CreatedAt.ToString("O")), new("retryCount", value.RetryCount)],
         maxLength: _options.StreamMaxLength, useApproximateMaxLength: true);
    }
    private static EventEnvelope Parse(NameValueEntry[] fields)
    {
        var values = fields.ToDictionary(x => x.Name.ToString(), x => x.Value.ToString());
        return new(Guid.Parse(values["eventId"]), values["eventType"], values["payload"], DateTimeOffset.Parse(values["createdAt"]), int.Parse(values["retryCount"]));
    }
}
