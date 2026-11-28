namespace Content.Server._Sunrise.WorldConversion;

/// <summary>
/// Стабильные слоты для возобновляемого обхода; удаление не сдвигает курсоры читателей.
/// </summary>
public sealed class WorldConversionEntityIndex
{
    private readonly List<EntityUid?> _slots = new();
    private readonly Dictionary<EntityUid, int> _indices = new();
    private readonly Stack<int> _free = new();

    public int Count => _slots.Count;
    public EntityUid? this[int index] => _slots[index];

    public void Add(EntityUid uid)
    {
        if (_indices.ContainsKey(uid))
            return;
        if (_free.TryPop(out var index))
        {
            _slots[index] = uid;
            _indices.Add(uid, index);
            return;
        }
        _indices.Add(uid, _slots.Count);
        _slots.Add(uid);
    }

    public void Remove(EntityUid uid)
    {
        if (!_indices.Remove(uid, out var index))
            return;
        _slots[index] = null;
        _free.Push(index);
    }

    public void Clear()
    {
        _slots.Clear();
        _indices.Clear();
        _free.Clear();
    }
}
