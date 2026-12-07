namespace AristaMcp.Server.Services;

public sealed class QueryEmbeddingCache
{
    private readonly int _capacity;
    private readonly Lock _syncLock = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, float[] Vector)>> _map;
    private readonly LinkedList<(string Key, float[] Vector)> _lru = new();
    private long _hits;
    private long _misses;

    public QueryEmbeddingCache(int capacity = 256)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _capacity = capacity;
        _map = new Dictionary<string, LinkedListNode<(string, float[])>>(capacity, StringComparer.Ordinal);
    }

    public long Hits => Interlocked.Read(ref _hits);
    public long Misses => Interlocked.Read(ref _misses);
    public int Count { get { lock (_syncLock) { return _map.Count; } } }

    public bool TryGet(string key, out float[] vector)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_syncLock)
        {
            if (_map.TryGetValue(key, out LinkedListNode<(string Key, float[] Vector)>? node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                Interlocked.Increment(ref _hits);
                vector = node.Value.Vector;
                return true;
            }
        }

        Interlocked.Increment(ref _misses);
        vector = [];
        return false;
    }

    public void Set(string key, float[] vector)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(vector);
        lock (_syncLock)
        {
            if (_map.TryGetValue(key, out LinkedListNode<(string Key, float[] Vector)>? existing))
            {
                _lru.Remove(existing);
                existing.Value = (key, vector);
                _lru.AddFirst(existing);
                return;
            }

            if (_map.Count >= _capacity && _lru.Last is not null)
            {
                LinkedListNode<(string Key, float[] Vector)> oldest = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }

            LinkedListNode<(string Key, float[] Vector)> node = new((key, vector));
            _lru.AddFirst(node);
            _map[key] = node;
        }
    }
}
