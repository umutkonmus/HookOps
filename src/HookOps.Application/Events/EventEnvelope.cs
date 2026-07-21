namespace HookOps.Application.Events;

public sealed record EventEnvelope(Guid EventId, string EventType, string Payload, DateTimeOffset CreatedAt, int RetryCount = 0);
public sealed record StreamEvent(string MessageId, EventEnvelope Envelope);
public sealed record DeliveryResult(bool Succeeded, int? StatusCode, string? Error, bool IsTransient)
{
    public static DeliveryResult Success(int statusCode) => new(true, statusCode, null, false);
    public static DeliveryResult Failure(int? statusCode, string error, bool transient) => new(false, statusCode, error, transient);
}
