namespace HookOps.Domain.Events;

public sealed class ApiKey
{
    private ApiKey() { }
    public ApiKey(Guid id, string name, string keyHash, DateTimeOffset createdAt)
    { Id = id; Name = name; KeyHash = keyHash; CreatedAt = createdAt; IsActive = true; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string KeyHash { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public bool IsActive { get; private set; }
    public void Revoke() => IsActive = false;
}
