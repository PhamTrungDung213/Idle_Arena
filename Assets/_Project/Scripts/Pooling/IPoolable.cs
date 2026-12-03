namespace AIArena.Pooling
{
    /// <summary>
    /// Lifecycle contract for objects managed by ObjectPool&lt;T&gt; and PoolManager.
    /// </summary>
    public interface IPoolable
    {
        string PoolKey { get; set; }
        void OnSpawned();
        void OnDespawned();
    }
}
