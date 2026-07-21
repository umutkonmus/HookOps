namespace HookOps.Domain.Events;

public sealed class WebhookRoute
{
    private WebhookRoute() { }
    public WebhookRoute(Guid id, string eventType, string url, DateTimeOffset createdAt)
    { Id = id; EventType = eventType; Url = url; CreatedAt = createdAt; IsActive = true; }
    public Guid Id { get; private set; }
    public string EventType { get; private set; } = null!;
    public string Url { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public bool IsActive { get; private set; }
    public void Update(string url) => Url = url;
    public void Disable() => IsActive = false;
}
