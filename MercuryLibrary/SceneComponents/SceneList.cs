using System.Collections;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// The things of one kind in a <see cref="Scene"/>. The game can change it while the scene is being drawn: whoever goes
/// through it sees it as it was when they began.
/// </summary>
public sealed class SceneList<T> : IReadOnlyCollection<T> where T : class
{
    private readonly Lock _lock = new();
    private volatile T[] _items = [];

    public int Count => _items.Length;

    public void Add(T item) => Change(x => [.. x, item]);

    /// <summary>Many at once, which is much quicker than one at a time.</summary>
    public void AddRange(IEnumerable<T> items)
    {
        T[] more = [.. items];
        Change(x => [.. x, .. more]);
    }

    public void Remove(T item) => Change(x => Array.IndexOf(x, item) is >= 0 and var at ? [.. x[..at], .. x[(at + 1)..]] : x);

    public void Clear() => Change(_ => []);

    /// <summary>These and nothing else.</summary>
    public void Set(IEnumerable<T> items)
    {
        T[] all = [.. items];
        Change(_ => all);
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>) _items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal T[] Now => _items;

    private void Change(Func<T[], T[]> change)
    {
        lock (_lock) _items = change(_items);
    }
}
