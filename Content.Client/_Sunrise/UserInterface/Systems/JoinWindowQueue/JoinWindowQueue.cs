namespace Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;

/// <summary>
/// Очередь последовательного открытия входных окон с поддержкой приоритетов, областей показа и дедупликации.
/// </summary>
public sealed class JoinWindowQueue
{
    private sealed record Entry(
        string Id,
        int Priority,
        long Sequence,
        JoinWindowScope Scope,
        Func<Action, bool> TryOpen);

    private readonly List<Entry> _pending = new();
    private Entry? _active;
    private long _nextSequence;
    private bool _processing;

    /// <summary>
    /// Вызывается, когда текущее активное окно завершило показ и очередь готова открыть следующее.
    /// </summary>
    public event Action? ActiveCompleted;

    /// <summary>
    /// Текущее активное состояние клиента.
    /// </summary>
    public JoinWindowScope CurrentScope { get; private set; } = JoinWindowScope.None;

    /// <summary>
    /// Есть ли сейчас открытое окно из очереди.
    /// </summary>
    public bool HasActive => _active != null;

    /// <summary>
    /// Идентификатор текущего открытого окна из очереди.
    /// </summary>
    public string? ActiveId => _active?.Id;

    /// <summary>
    /// Область показа текущего открытого окна из очереди.
    /// </summary>
    public JoinWindowScope ActiveScope => _active?.Scope ?? JoinWindowScope.None;

    /// <summary>
    /// Количество ожидающих в очереди окон.
    /// </summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Проверяет, находится ли окно с указанным идентификатором в очереди или открыто прямо сейчас.
    /// </summary>
    public bool IsQueuedOrActive(string id)
    {
        if (_active?.Id == id)
            return true;

        for (var i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Id == id)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Добавляет окно в очередь. Возвращает <c>false</c>, если окно с таким <paramref name="id"/> уже в очереди или открыто.
    /// </summary>
    public bool Enqueue(
        string id,
        Func<Action, bool> tryOpen,
        int priority = JoinWindowPriority.Default,
        JoinWindowScope scope = JoinWindowScope.Any)
    {
        if (string.IsNullOrWhiteSpace(id) || scope == JoinWindowScope.None)
            return false;

        if (IsQueuedOrActive(id))
            return false;

        _pending.Add(new Entry(id, priority, _nextSequence++, scope, tryOpen));
        return true;
    }

    /// <summary>
    /// Удаляет окно из очереди или снимает его с активного слота, если оно сейчас открыто.
    /// </summary>
    public bool Cancel(string id)
    {
        if (_active?.Id == id)
        {
            _active = null;
            ActiveCompleted?.Invoke();
            return true;
        }

        for (var i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Id != id)
                continue;

            _pending.RemoveAt(i);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Завершает текущее активное окно, если его идентификатор совпадает с <paramref name="id"/>.
    /// </summary>
    public bool Complete(string id)
    {
        if (_active?.Id != id)
            return false;

        _active = null;
        ActiveCompleted?.Invoke();
        return true;
    }

    /// <summary>
    /// Обновляет текущую область показа очереди.
    /// </summary>
    public void SetScope(JoinWindowScope scope)
    {
        CurrentScope = scope;
    }

    /// <summary>
    /// Удаляет ожидающие (и при необходимости сбрасывает активное) записи, которые были привязаны только к <paramref name="exitedScope"/>.
    /// Возвращает <c>true</c>, если при этом было сброшено активное окно.
    /// </summary>
    public bool DropScopeEntries(JoinWindowScope exitedScope)
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            if ((_pending[i].Scope & ~exitedScope) == JoinWindowScope.None)
                _pending.RemoveAt(i);
        }

        if (_active != null && (_active.Scope & ~exitedScope) == JoinWindowScope.None)
        {
            _active = null;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Полностью очищает очередь и сбрасывает активное окно.
    /// </summary>
    public void Clear()
    {
        _pending.Clear();
        _active = null;
    }

    /// <summary>
    /// Пытается открыть следующее подходящее по <see cref="CurrentScope"/> окно с наивысшим приоритетом.
    /// </summary>
    public bool TryProcessNext(Action<string, Exception>? onError = null)
    {
        if (_processing || _active != null || CurrentScope == JoinWindowScope.None)
            return false;

        _processing = true;
        try
        {
            while (_active == null && CurrentScope != JoinWindowScope.None)
            {
                var nextIndex = FindNextEligibleIndex();
                if (nextIndex < 0)
                    return false;

                var entry = _pending[nextIndex];
                _pending.RemoveAt(nextIndex);
                _active = entry;

                var completed = false;
                void OnCompleted()
                {
                    if (completed)
                        return;

                    completed = true;
                    if (_active != entry)
                        return;

                    _active = null;
                    ActiveCompleted?.Invoke();
                }

                var opened = false;
                try
                {
                    opened = entry.TryOpen(OnCompleted);
                }
                catch (Exception ex)
                {
                    onError?.Invoke(entry.Id, ex);
                }

                if (!opened)
                {
                    if (_active == entry)
                        _active = null;
                    continue;
                }

                if (_active != null)
                    return true;
            }

            return false;
        }
        finally
        {
            _processing = false;
        }
    }

    private int FindNextEligibleIndex()
    {
        var bestIndex = -1;
        Entry? bestEntry = null;

        for (var i = 0; i < _pending.Count; i++)
        {
            var candidate = _pending[i];
            if ((candidate.Scope & CurrentScope) == JoinWindowScope.None)
                continue;

            if (bestEntry == null ||
                candidate.Priority < bestEntry.Priority ||
                (candidate.Priority == bestEntry.Priority && candidate.Sequence < bestEntry.Sequence))
            {
                bestEntry = candidate;
                bestIndex = i;
            }
        }

        return bestIndex;
    }
}
