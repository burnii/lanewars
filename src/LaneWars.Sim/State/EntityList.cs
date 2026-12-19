using System.Collections;

namespace LaneWars.Sim;

/// <summary>Anything with a stable id that is unique within a match and never reused.</summary>
public interface IEntity
{
    int Id { get; }
    bool IsAlive { get; }
}

/// <summary>
/// A read-only list of live entities in ascending id order. Enumerating it with <c>foreach</c> does not allocate.
/// The content changes on every <see cref="Match.Step"/>; do not keep indices across steps, keep ids.
/// </summary>
public sealed class EntityList<T> : IReadOnlyList<T> where T : class, IEntity
{
    private readonly List<T> _items = new();

    public int Count => _items.Count;

    public T this[int index] => _items[index];

    /// <summary>Finds an entity by id (binary search).</summary>
    public bool TryGet(int id, out T entity)
    {
        int lo = 0;
        int hi = _items.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int midId = _items[mid].Id;
            if (midId == id)
            {
                entity = _items[mid];
                return true;
            }
            if (midId < id) lo = mid + 1;
            else hi = mid - 1;
        }
        entity = null!;
        return false;
    }

    public T? Find(int id) => TryGet(id, out var e) ? e : null;

    public List<T>.Enumerator GetEnumerator() => _items.GetEnumerator();
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    /// <summary>Ids only ever grow, so appending keeps the list sorted.</summary>
    internal void Add(T item) => _items.Add(item);

    internal void Clear() => _items.Clear();

    /// <summary>Drops dead entities, keeping the order.</summary>
    internal void RemoveDead()
    {
        int write = 0;
        for (int read = 0; read < _items.Count; read++)
        {
            var item = _items[read];
            if (!item.IsAlive) continue;
            if (write != read) _items[write] = item;
            write++;
        }
        if (write < _items.Count) _items.RemoveRange(write, _items.Count - write);
    }
}
