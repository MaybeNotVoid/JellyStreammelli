namespace Jellyfin.Plugin.DirectStream.Resilience;

/// <summary>
/// Thread-safe, strictly bounded LRU cache with per-entry TTL.
/// Prevents unbounded memory growth under heavy search load.
/// </summary>
public sealed class BoundedLruCache<TKey, TValue>
    where TKey : notnull
{
    private readonly int _capacity;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _sync = new();
    private readonly Dictionary<TKey, LinkedListNode<CacheEntry>> _map;
    private readonly LinkedList<CacheEntry> _lru = new();

    public BoundedLruCache(int capacity, IEqualityComparer<TKey>? comparer = null, Func<DateTimeOffset>? clock = null)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be greater than zero.");
        }

        _capacity = capacity;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _map = new Dictionary<TKey, LinkedListNode<CacheEntry>>(capacity, comparer);
    }

    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _map.Count;
            }
        }
    }

    public bool TryGet(TKey key, out TValue value)
    {
        var now = _clock();
        lock (_sync)
        {
            if (_map.TryGetValue(key, out var node))
            {
                if (node.Value.ExpiresAt <= now)
                {
                    _lru.Remove(node);
                    _map.Remove(key);
                    value = default!;
                    return false;
                }

                _lru.Remove(node);
                _lru.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }

        value = default!;
        return false;
    }

    public void Set(TKey key, TValue value, TimeSpan ttl)
    {
        if (ttl <= TimeSpan.Zero)
        {
            return;
        }

        var expiresAt = _clock().Add(ttl);
        lock (_sync)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                existing.Value = new CacheEntry(key, value, expiresAt);
                _lru.Remove(existing);
                _lru.AddFirst(existing);
                return;
            }

            if (_map.Count >= _capacity && _lru.Last is not null)
            {
                var victim = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(victim.Value.Key);
            }

            var node = new LinkedListNode<CacheEntry>(new CacheEntry(key, value, expiresAt));
            _lru.AddFirst(node);
            _map[key] = node;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    private readonly record struct CacheEntry(TKey Key, TValue Value, DateTimeOffset ExpiresAt);
}
