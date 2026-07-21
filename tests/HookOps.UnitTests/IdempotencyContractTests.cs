namespace HookOps.UnitTests;

public sealed class IdempotencyContractTests
{
    [Fact]
    public void AtomicAcquire_AllowsOnlyOneOwner()
    {
        var store = new InMemoryAtomicStore(); var id = Guid.NewGuid();
        Assert.True(store.TryAcquire(id)); Assert.False(store.TryAcquire(id));
        store.Release(id); Assert.True(store.TryAcquire(id));
    }
    private sealed class InMemoryAtomicStore
    {
        private readonly HashSet<Guid> _owned = [];
        public bool TryAcquire(Guid id) { lock (_owned) return _owned.Add(id); }
        public void Release(Guid id) { lock (_owned) _owned.Remove(id); }
    }
}
