namespace Content.Shared.CF.Algorithms;

/// <summary>
/// Lists that are used again, for code that runs often and only needs a list for a moment. A shared scratch field
/// breaks when the code that fills it is called again from inside its own loop, as a reaction in the middle of a spell
/// does. Each <see cref="Rent"/> gives another list, so nesting is safe:
/// <code>
/// using var near = _pool.Rent();
/// _space.GetEntitiesInRadius(here, 6f, near.List);
/// </code>
/// Never keep the list past the <c>using</c>. For the game thread only.
/// </summary>
public sealed class CFBufferPool<T>
{
    /// <summary>A list that once held a crowd is let go rather than kept for good.</summary>
    private const int LargestKept = 1024;

    private readonly Stack<List<T>> _free = new();

    public Lease Rent()
    {
        return new Lease(this, _free.TryPop(out var list) ? list : new List<T>());
    }

    private void Return(List<T> list)
    {
        list.Clear();
        if (list.Capacity <= LargestKept)
            _free.Push(list);
    }

    public readonly struct Lease : IDisposable
    {
        private readonly CFBufferPool<T> _pool;
        public readonly List<T> List;

        public Lease(CFBufferPool<T> pool, List<T> list)
        {
            _pool = pool;
            List = list;
        }

        public void Dispose()
        {
            _pool.Return(List);
        }
    }
}
