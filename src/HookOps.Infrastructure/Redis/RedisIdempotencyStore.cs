using HookOps.Application.Abstractions;
using StackExchange.Redis;

namespace HookOps.Infrastructure.Redis;

public sealed class RedisIdempotencyStore(IConnectionMultiplexer redis) : IIdempotencyStore
{
    private readonly IDatabase _db = redis.GetDatabase();
    private static RedisKey Key(Guid id) => $"idempotency:event:{id:N}";
    public Task<bool> TryAcquireAsync(Guid id, TimeSpan lease, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return _db.StringSetAsync(Key(id), "processing", lease, When.NotExists); }
    public async Task<bool> IsCompletedAsync(Guid id, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return await _db.StringGetAsync(Key(id)) == "completed"; }
    public Task MarkCompletedAsync(Guid id, TimeSpan retention, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return _db.StringSetAsync(Key(id), "completed", retention); }
    public Task ReleaseAsync(Guid id, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return _db.KeyDeleteAsync(Key(id)); }
}
