namespace Zinc.Pty;

/// <summary>
/// Counts objects of one kind, such as panes or windows, by whether they're open, and whether a closed one is still in
/// memory. It refers to each object weakly, so it never keeps one alive. A closed object counts until the garbage
/// collector frees it, so one that goes on counting through forced collections is being held by something.
/// </summary>
public sealed class LiveObjects
{
    private readonly Lock _gate = new();
    private readonly List<(WeakReference<object> Object, bool IsClosed)> _objects = [];

    /// <summary>Starts counting <paramref name="opened"/> as open.</summary>
    public void Add(object opened)
    {
        lock (_gate)
        {
            // With the debug log off, nothing calls Count, so the freed ones are dropped here too, or the list would grow
            // for as long as Zinc runs.
            _objects.RemoveAll(o => !o.Object.TryGetTarget(out _));
            _objects.Add((new WeakReference<object>(opened), false));
        }
    }

    /// <summary>Counts <paramref name="closed"/> as closed from now on.</summary>
    public void MarkClosed(object closed)
    {
        lock (_gate)
        {
            for (var i = 0; i < _objects.Count; i++)
            {
                if (_objects[i].Object.TryGetTarget(out var target) && ReferenceEquals(target, closed))
                {
                    _objects[i] = (_objects[i].Object, true);
                }
            }
        }
    }

    /// <summary>How many are open, and how many are closed but not freed.</summary>
    public (int Open, int Closed) Count()
    {
        lock (_gate)
        {
            _objects.RemoveAll(o => !o.Object.TryGetTarget(out _));
            var closed = _objects.Count(o => o.IsClosed);
            return (_objects.Count - closed, closed);
        }
    }
}
