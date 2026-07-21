using HookOps.Application.Events;
using HookOps.Domain.Events;

namespace HookOps.Application.Abstractions;

public interface IEventStream
{
    Task PublishAsync(EventEnvelope envelope, CancellationToken cancellationToken);
    Task EnsureConsumerGroupAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<StreamEvent>> ReadAsync(string consumer, int count, CancellationToken cancellationToken);
    Task<IReadOnlyList<StreamEvent>> ClaimStaleAsync(string consumer, TimeSpan minimumIdleTime, int count, CancellationToken cancellationToken);
    Task AcknowledgeAsync(string messageId, CancellationToken cancellationToken);
    Task ScheduleRetryAsync(EventEnvelope envelope, DateTimeOffset dueAt, string error, CancellationToken cancellationToken);
    Task MoveDueRetriesAsync(DateTimeOffset now, CancellationToken cancellationToken);
    Task MoveToDeadLetterAsync(EventEnvelope envelope, string failureReason, string lastError, CancellationToken cancellationToken);
}

public interface IIdempotencyStore
{
    Task<bool> TryAcquireAsync(Guid eventId, TimeSpan lease, CancellationToken cancellationToken);
    Task<bool> IsCompletedAsync(Guid eventId, CancellationToken cancellationToken);
    Task MarkCompletedAsync(Guid eventId, TimeSpan retention, CancellationToken cancellationToken);
    Task ReleaseAsync(Guid eventId, CancellationToken cancellationToken);
}

public interface IEventRepository
{
    Task AddWithOutboxAsync(EventRecord record, EventEnvelope envelope, CancellationToken cancellationToken);
    Task<EventRecord?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IWebhookDeliveryClient
{
    Task<DeliveryResult> DeliverAsync(EventEnvelope envelope, CancellationToken cancellationToken);
}

public interface IClock { DateTimeOffset UtcNow { get; } }
