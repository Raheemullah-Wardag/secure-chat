namespace SecureChat.Api.DSA;

public class LruCache<TKey, TValue> where TKey : notnull
{
    // 1. Doubly Linked List Node
    private sealed class Node
    {
        public TKey Key { get; }
        public TValue Value { get; set; }
        public Node? Prev { get; set; }
        public Node? Next { get; set; }

        public Node(TKey key, TValue value)
        {
            Key = key;
            Value = value;
        }
    }

    private readonly int _capacity;
    private readonly Dictionary<TKey, Node> _map;
    private readonly Node _head; // Sentinel dummy head (Head.Next = Most Recently Used)
    private readonly Node _tail; // Sentinel dummy tail (Tail.Prev = Least Recently Used)
    private readonly object _lock = new();

    // Optional metrics for evaluation/viva demo
    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public int Evictions { get; private set; }

    public LruCache(int capacity)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be >= 1.");

        _capacity = capacity;
        _map = new Dictionary<TKey, Node>(capacity);

        _head = new Node(default!, default!);
        _tail = new Node(default!, default!);
        _head.Next = _tail;
        _tail.Prev = _head;
    }

    public int Count
    {
        get { lock (_lock) return _map.Count; }
    }

    // O(1) Lookup + Promote to Head
    public bool TryGet(TKey key, out TValue? value)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out Node? node))
            {
                MoveToHead(node);
                Hits++;
                value = node.Value;
                return true;
            }

            Misses++;
            value = default;
            return false;
        }
    }

    // O(1) Insert or Update + Evict Tail if at capacity
    public void Put(TKey key, TValue value)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out Node? existing))
            {
                existing.Value = value;
                MoveToHead(existing);
                return;
            }

            if (_map.Count >= _capacity)
            {
                EvictTail();
            }

            var newNode = new Node(key, value);
            AddAfterHead(newNode);
            _map[key] = newNode;
        }
    }

    // O(1) Promote existing key (e.g., when a new message arrives in this conversation)
    public bool Touch(TKey key)
    {
        lock (_lock)
        {
            if (!_map.TryGetValue(key, out Node? node))
                return false;

            MoveToHead(node);
            return true;
        }
    }

    // Returns cached items ordered from Most Recently Used -> Least Recently Used: O(K)
    public List<TValue> GetAllMostRecentFirst()
    {
        lock (_lock)
        {
            var result = new List<TValue>(_map.Count);
            Node curr = _head.Next!;
            while (curr != _tail)
            {
                result.Add(curr.Value);
                curr = curr.Next!;
            }
            return result;
        }
    }

    public void RecordMiss()
    {
        lock (_lock) Misses++;
    }

    public void RecordHit()
    {
        lock (_lock) Hits++;
    }

    // --- Private O(1) Doubly Linked List Pointer Helpers ---

    private void AddAfterHead(Node node)
    {
        node.Prev = _head;
        node.Next = _head.Next;
        _head.Next!.Prev = node;
        _head.Next = node;
    }

    private void RemoveNode(Node node)
    {
        node.Prev!.Next = node.Next;
        node.Next!.Prev = node.Prev;
        node.Prev = null;
        node.Next = null;
    }

    private void MoveToHead(Node node)
    {
        RemoveNode(node);
        AddAfterHead(node);
    }

    private void EvictTail()
    {
        Node? lru = _tail.Prev;
        if (lru is null || lru == _head) return;

        RemoveNode(lru);
        _map.Remove(lru.Key);
        Evictions++;
    }
}