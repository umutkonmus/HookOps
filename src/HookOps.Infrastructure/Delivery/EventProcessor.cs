using HookOps.Application.Abstractions;
using HookOps.Application.Events;
using HookOps.Domain.Events;
using Microsoft.Extensions.Logging;

namespace HookOps.Infrastructure.Delivery;

public sealed class EventProcessor(
    IIdempotencyStore idempotency, IWebhookDeliveryClient deliveryClient, IEventRepository repository,
    IEventStream stream, RetryPolicy retryPolicy, IClock clock, ILogger<EventProcessor> logger)
{
    public async Task ProcessAsync(StreamEvent streamEvent, CancellationToken ct)
    {
        var value = streamEvent.Envelope;
        if (!await idempotency.TryAcquireAsync(value.EventId, TimeSpan.FromMinutes(2), ct))
        {
            if (await idempotency.IsCompletedAsync(value.EventId, ct))
            {
                await stream.AcknowledgeAsync(streamEvent.MessageId, ct);
            }
            else
                logger.LogInformation("Event {EventId} is already processing; leaving message pending", value.EventId);
            return;
        }
        try
        {
            var record = await repository.GetAsync(value.EventId, ct);
            if (record is null) { await DeadLetterAsync(streamEvent, "Event history was not found.", "Missing database record", null, ct); return; }
            if (record.Status == EventStatus.Delivered)
            {
                await idempotency.MarkCompletedAsync(value.EventId, TimeSpan.FromDays(7), ct);
                await stream.AcknowledgeAsync(streamEvent.MessageId, ct); return;
            }
            record.MarkProcessing();
            var attemptNumber = record.DeliveryAttempts.Count == 0 ? 1 : record.DeliveryAttempts.Max(x => x.AttemptNumber) + 1;
            var attempt = new DeliveryAttempt(value.EventId, attemptNumber, clock.UtcNow);
            record.DeliveryAttempts.Add(attempt);
            var result = await deliveryClient.DeliverAsync(value, ct);
            attempt.Complete(result.Succeeded, result.StatusCode, result.Error, clock.UtcNow);
            if (result.Succeeded)
            {
                record.MarkDelivered(clock.UtcNow); await repository.SaveChangesAsync(ct);
                await idempotency.MarkCompletedAsync(value.EventId, TimeSpan.FromDays(7), ct);
                await stream.AcknowledgeAsync(streamEvent.MessageId, ct);
                HookOpsMetrics.DeliveriesSucceeded.Add(1, new KeyValuePair<string, object?>("event.type", value.EventType));
                logger.LogInformation("Delivered event {EventId} on attempt {Attempt}", value.EventId, attempt.AttemptNumber); return;
            }
            if (!result.IsTransient || value.RetryCount >= retryPolicy.MaxRetries)
            { await DeadLetterAsync(streamEvent, result.IsTransient ? "Retry limit exhausted" : "Permanent webhook failure", result.Error!, record, ct); return; }
            record.MarkRetrying(); await repository.SaveChangesAsync(ct);
            var next = value with { RetryCount = value.RetryCount + 1 };
            await stream.ScheduleRetryAsync(next, clock.UtcNow + retryPolicy.GetDelay(next.RetryCount), result.Error!, ct);
            await idempotency.ReleaseAsync(value.EventId, ct);
            await stream.AcknowledgeAsync(streamEvent.MessageId, ct);
            HookOpsMetrics.DeliveriesRetried.Add(1, new KeyValuePair<string, object?>("event.type", value.EventType));
        }
        catch { await idempotency.ReleaseAsync(value.EventId, CancellationToken.None); throw; }
    }
    private async Task DeadLetterAsync(StreamEvent message, string reason, string error, EventRecord? record, CancellationToken ct)
    {
        if (record is not null) { record.MarkDeadLettered(clock.UtcNow); await repository.SaveChangesAsync(ct); }
        await stream.MoveToDeadLetterAsync(message.Envelope, reason, error, ct);
        await idempotency.MarkCompletedAsync(message.Envelope.EventId, TimeSpan.FromDays(7), ct);
        await stream.AcknowledgeAsync(message.MessageId, ct);
        HookOpsMetrics.DeliveriesDeadLettered.Add(1, new KeyValuePair<string, object?>("event.type", message.Envelope.EventType));
        logger.LogError("Dead-lettered event {EventId}: {Reason}", message.Envelope.EventId, reason);
    }
}
