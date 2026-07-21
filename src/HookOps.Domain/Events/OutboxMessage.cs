namespace HookOps.Domain.Events;

public sealed class OutboxMessage
{
    private OutboxMessage() { }
    public OutboxMessage(Guid id, string payload, DateTimeOffset occurredAt)
    { Id = id; Payload = payload; OccurredAt = occurredAt; }
    public Guid Id { get; private set; }
    public string Payload { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public int PublishAttempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public void MarkPublished(DateTimeOffset at) { PublishedAt = at; PublishAttempts++; LastError = null; NextAttemptAt = null; }
    public void MarkFailed(string error, DateTimeOffset now)
    {
        PublishAttempts++; LastError = error.Length <= 2000 ? error : error[..2000];
        NextAttemptAt = now.AddSeconds(Math.Min(300, Math.Pow(2, PublishAttempts)));
    }
}
