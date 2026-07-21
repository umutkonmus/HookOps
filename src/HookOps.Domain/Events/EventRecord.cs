namespace HookOps.Domain.Events;

public sealed class EventRecord
{
    private EventRecord() { }
    public EventRecord(Guid id, string eventType, string payload, DateTimeOffset createdAt)
    {
        Id = id; EventType = eventType; Payload = payload; CreatedAt = createdAt; Status = EventStatus.Accepted;
    }
    public Guid Id { get; private set; }
    public string EventType { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public EventStatus Status { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public List<DeliveryAttempt> DeliveryAttempts { get; private set; } = [];
    public void MarkProcessing() => Status = EventStatus.Processing;
    public void MarkDelivered(DateTimeOffset at) { Status = EventStatus.Delivered; CompletedAt = at; }
    public void MarkRetrying() => Status = EventStatus.Retrying;
    public void MarkDeadLettered(DateTimeOffset at) { Status = EventStatus.DeadLettered; CompletedAt = at; }
}

public sealed class DeliveryAttempt
{
    private DeliveryAttempt() { }
    public DeliveryAttempt(Guid eventId, int attemptNumber, DateTimeOffset startedAt)
    { Id = Guid.NewGuid(); EventId = eventId; AttemptNumber = attemptNumber; StartedAt = startedAt; }
    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public int AttemptNumber { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public int? StatusCode { get; private set; }
    public string? Error { get; private set; }
    public bool Succeeded { get; private set; }
    public void Complete(bool succeeded, int? statusCode, string? error, DateTimeOffset at)
    { Succeeded = succeeded; StatusCode = statusCode; Error = error; CompletedAt = at; }
}
