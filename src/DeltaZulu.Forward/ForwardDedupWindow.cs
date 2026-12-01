namespace DeltaZulu.Forward;

internal enum ForwardBatchAdmission
{
    Started,
    AlreadyCommitted,
    InProgress,
    CapacityExhausted
}

/// <summary>
/// A bounded committed-batch cache and separate bounded in-flight set.
/// A collector may share this instance across sessions. It is not a durable
/// receipt store; the collector owns persistent idempotency across restarts.
/// </summary>
public sealed class ForwardDedupWindow
{
    private readonly int _capacity;
    private readonly object _gate = new();
    private readonly Queue<Guid> _order;
    private readonly HashSet<Guid> _committed;
    private readonly HashSet<Guid> _pending;

    /// <summary>Initializes a window with independent committed and in-flight limits.</summary>
    public ForwardDedupWindow(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Dedup window capacity must be positive.");
        }

        _capacity = capacity;
        _committed = new HashSet<Guid>();
        _pending = new HashSet<Guid>();
        _order = new Queue<Guid>();
    }

    /// <summary>Gets the maximum number of committed entries and, separately, pending entries.</summary>
    public int Capacity => _capacity;

    /// <summary>Gets the number of committed batch identifiers currently cached.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _committed.Count;
            }
        }
    }

    /// <summary>Determines whether an identifier is known to have committed.</summary>
    public bool Contains(Guid batchId)
    {
        lock (_gate)
        {
            return _committed.Contains(batchId);
        }
    }

    internal ForwardBatchAdmission Begin(Guid batchId)
    {
        lock (_gate)
        {
            if (_committed.Contains(batchId))
            {
                return ForwardBatchAdmission.AlreadyCommitted;
            }

            if (_pending.Contains(batchId))
            {
                return ForwardBatchAdmission.InProgress;
            }

            if (_pending.Count >= _capacity)
            {
                return ForwardBatchAdmission.CapacityExhausted;
            }

            _pending.Add(batchId);
            return ForwardBatchAdmission.Started;
        }
    }

    internal void Complete(Guid batchId, bool committed)
    {
        lock (_gate)
        {
            if (!_pending.Remove(batchId))
            {
                throw new InvalidOperationException("No pending admission for this batch.");
            }

            if (committed)
            {
                _committed.Add(batchId);
                _order.Enqueue(batchId);
                if (_order.Count > _capacity)
                {
                    _committed.Remove(_order.Dequeue());
                }
            }
        }
    }
}
