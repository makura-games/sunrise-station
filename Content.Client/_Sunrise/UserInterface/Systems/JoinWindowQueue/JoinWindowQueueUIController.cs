using Content.Client._Sunrise.Lobby;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Info;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;

/// <summary>
/// Общая очередь входных окон при подключении игрока к серверу и входе в лобби.
/// Гарантирует последовательное открытие окон по приоритету после закрытия предыдущего окна и окна правил.
/// </summary>
public sealed partial class JoinWindowQueueUIController : UIController,
    IOnStateEntered<SunriseLobbyState>,
    IOnStateExited<SunriseLobbyState>,
    IOnStateEntered<GameplayState>,
    IOnStateExited<GameplayState>
{
    [Dependency] private InfoUIController _info = default!;
    [Dependency] private INetManager _netManager = default!;

    private readonly JoinWindowQueue _queue = new();

    private BaseWindow? _activeWindow;
    private Action? _activeWindowOnClose;
    private Action? _activeWindowCompleted;
    private bool _needsProcess;

    protected override string SawmillName => "join_window_queue";

    public override void Initialize()
    {
        base.Initialize();

        _queue.ActiveCompleted += OnQueueActiveCompleted;
        _info.RulesInformationUpdated += RequestProcess;
        _info.RulesPopupClosed += RequestProcess;
        _netManager.Connected += OnConnected;
        _netManager.Disconnect += OnDisconnected;
    }

    /// <summary>
    /// Ставит в очередь обычное окно <see cref="BaseWindow"/>.
    /// Делегат <paramref name="openWindow"/> должен открыть окно и вернуть его, либо вернуть <c>null</c>, если показ не нужен.
    /// Следующее окно откроется автоматически после закрытия этого окна.
    /// </summary>
    public bool EnqueueWindow(
        string id,
        Func<BaseWindow?> openWindow,
        int priority = JoinWindowPriority.Default,
        JoinWindowScope scope = JoinWindowScope.Any)
    {
        return Enqueue(id, onCompleted =>
        {
            var window = openWindow();
            if (window == null || window.Disposed || !window.IsOpen)
                return false;

            TrackActiveWindow(window, onCompleted);
            return true;
        }, priority, scope);
    }

    /// <summary>
    /// Ставит в очередь произвольный интерфейс (например, полноэкранный оверлей или многошаговый сценарий).
    /// Делегат <paramref name="tryOpen"/> должен вернуть <c>true</c> при открытии и вызвать переданный колбэк при закрытии.
    /// </summary>
    public bool Enqueue(
        string id,
        Func<Action, bool> tryOpen,
        int priority = JoinWindowPriority.Default,
        JoinWindowScope scope = JoinWindowScope.Any)
    {
        if (!_queue.Enqueue(id, tryOpen, priority, scope))
            return false;

        RequestProcess();
        return true;
    }

    /// <summary>
    /// Отменяет ожидающее окно в очереди или освобождает слот, если оно сейчас активно.
    /// </summary>
    public bool Cancel(string id)
    {
        if (_queue.ActiveId == id)
            UntrackActiveWindow();

        var cancelled = _queue.Cancel(id);
        if (cancelled)
            RequestProcess();

        return cancelled;
    }

    /// <summary>
    /// Проверяет, находится ли окно с указанным идентификатором в очереди или открыто прямо сейчас.
    /// </summary>
    public bool IsQueuedOrActive(string id)
    {
        return _queue.IsQueuedOrActive(id);
    }

    public void OnStateEntered(SunriseLobbyState state)
    {
        _queue.SetScope(JoinWindowScope.Lobby);
        RequestProcess();
    }

    public void OnStateExited(SunriseLobbyState state)
    {
        HandleScopeExited(JoinWindowScope.Lobby);
    }

    public void OnStateEntered(GameplayState state)
    {
        _queue.SetScope(JoinWindowScope.Gameplay);
        RequestProcess();
    }

    public void OnStateExited(GameplayState state)
    {
        HandleScopeExited(JoinWindowScope.Gameplay);
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_activeWindow != null && (_activeWindow.Disposed || !_activeWindow.IsOpen))
        {
            var completed = _activeWindowCompleted;
            UntrackActiveWindow();
            completed?.Invoke();
        }

        if (!_needsProcess || !CanProcess())
            return;

        _needsProcess = false;
        _queue.TryProcessNext(OnEntryError);
    }

    private bool CanProcess()
    {
        return _queue.CurrentScope != JoinWindowScope.None &&
               _info.HasRulesInformation &&
               !_info.IsRulesPopupOpen;
    }

    private void RequestProcess()
    {
        _needsProcess = true;
    }

    private void OnQueueActiveCompleted()
    {
        RequestProcess();
    }

    private void HandleScopeExited(JoinWindowScope exitedScope)
    {
        if ((_queue.ActiveScope & ~exitedScope) == JoinWindowScope.None)
            UntrackActiveWindow();

        if (_queue.DropScopeEntries(exitedScope))
            RequestProcess();

        if (_queue.CurrentScope == exitedScope)
            _queue.SetScope(JoinWindowScope.None);
    }

    private void OnConnected(object? sender, NetChannelArgs args)
    {
        UntrackActiveWindow();
        _queue.Clear();
        _needsProcess = false;
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        UntrackActiveWindow();
        _queue.Clear();
        _queue.SetScope(JoinWindowScope.None);
        _needsProcess = false;
    }

    private void TrackActiveWindow(BaseWindow window, Action onCompleted)
    {
        UntrackActiveWindow();

        _activeWindow = window;
        _activeWindowCompleted = onCompleted;
        _activeWindowOnClose = () =>
        {
            var completed = _activeWindowCompleted;
            UntrackActiveWindow();
            completed?.Invoke();
        };

        window.OnClose += _activeWindowOnClose;
    }

    private void UntrackActiveWindow()
    {
        if (_activeWindow != null && _activeWindowOnClose != null)
            _activeWindow.OnClose -= _activeWindowOnClose;

        _activeWindow = null;
        _activeWindowOnClose = null;
        _activeWindowCompleted = null;
    }

    private void OnEntryError(string id, Exception ex)
    {
        Log.Error($"Failed to open queued join window '{id}': {ex}");
    }
}
