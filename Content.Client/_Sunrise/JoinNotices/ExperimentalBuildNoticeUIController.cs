using Content.Client._Sunrise.Lobby;
using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Shared._Sunrise.JoinNotices;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.JoinNotices;

/// <summary>
/// Контроллер окна уведомления об экспериментальном билде.
/// Подключается к общей очереди входных окон с критическим приоритетом.
/// </summary>
public sealed partial class ExperimentalBuildNoticeUIController : UIController,
    IOnStateEntered<SunriseLobbyState>,
    IOnStateEntered<GameplayState>
{
    private const string JoinWindowId = "sunrise-experimental-build-notice";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private INetManager _netManager = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;

    private ExperimentalBuildNoticeWindow? _window;
    private bool _shownThisSession;

    protected override string SawmillName => "experimental_build_notice";

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OnValueChanged(SunriseCCVars.ExperimentalBuildNoticeId, _ => TryEnqueueNotice());
        _netManager.Disconnect += OnDisconnected;
    }

    public void OnStateEntered(SunriseLobbyState state)
    {
        TryEnqueueNotice();
    }

    public void OnStateEntered(GameplayState state)
    {
        TryEnqueueNotice();
    }

    /// <summary>
    /// Переключает окно уведомления об экспериментальном билде вручную.
    /// </summary>
    public void ToggleWindow()
    {
        if (_window is { Disposed: false, IsOpen: true })
        {
            _window.Close();
            return;
        }

        OpenWindow();
    }

    /// <summary>
    /// Открывает текущее настроенное окно экспериментального билда вручную.
    /// </summary>
    public bool OpenWindow()
    {
        if (!TryGetConfiguredPrototype(out var proto))
            return false;

        _joinWindowQueue.Cancel(JoinWindowId);
        return OpenWindowInternal(proto) != null;
    }

    private void TryEnqueueNotice()
    {
        if (_window != null || !TryGetConfiguredPrototype(out var proto))
            return;

        var features = JoinNoticeStorage.CollectFeatures(_prototype, proto.ID);
        var currentHash = JoinNoticeStorage.ComputeHash(proto, features);
        if (!ShouldShow(proto, currentHash))
            return;

        _joinWindowQueue.EnqueueWindow(
            JoinWindowId,
            () => TryOpenQueuedNotice(proto, currentHash),
            JoinWindowPriority.Critical,
            JoinWindowScope.Any);
    }

    private BaseWindow? TryOpenQueuedNotice(ExperimentalBuildNoticePrototype proto, string currentHash)
    {
        if (_window != null || !ShouldShow(proto, currentHash))
            return null;

        var window = OpenWindowInternal(proto);
        if (window == null)
            return null;

        _shownThisSession = true;
        if (proto.Frequency == JoinNoticeFrequency.OncePerContent)
        {
            _cfg.SetCVar(SunriseCCVars.ExperimentalBuildLastSeenHash, currentHash);
            _cfg.SaveToFile();
        }

        return window;
    }

    private bool ShouldShow(ExperimentalBuildNoticePrototype proto, string currentHash)
    {
        return proto.Frequency switch
        {
            JoinNoticeFrequency.OncePerSession => !_shownThisSession,
            JoinNoticeFrequency.Always => true,
            JoinNoticeFrequency.OncePerContent or JoinNoticeFrequency.UntilDismissed =>
                _cfg.GetCVar(SunriseCCVars.ExperimentalBuildLastSeenHash) != currentHash,
            _ => !_shownThisSession,
        };
    }

    private ExperimentalBuildNoticeWindow? OpenWindowInternal(ExperimentalBuildNoticePrototype proto)
    {
        if (_window is { Disposed: false, IsOpen: true })
        {
            _window.MoveToFront();
            return _window;
        }

        var features = JoinNoticeStorage.CollectFeatures(_prototype, proto.ID);
        var window = UIManager.CreateWindow<ExperimentalBuildNoticeWindow>();
        window.Configure(proto, features);
        window.OnClose += () =>
        {
            if (_window == window)
                _window = null;
        };

        var viewport = UIManager.WindowRoot.Size;
        if (viewport is { X: > 0, Y: > 0 })
        {
            var maxWidth = Math.Max(640, viewport.X - 40);
            var maxHeight = Math.Max(420, viewport.Y - 40);
            window.MinSize = new(Math.Min(760, maxWidth), Math.Min(480, maxHeight));
            window.MaxSize = new(maxWidth, maxHeight);
            window.SetSize = new(Math.Min(1160, maxWidth), Math.Min(680, maxHeight));
        }

        _window = window;
        window.OpenCentered();
        return window;
    }

    private bool TryGetConfiguredPrototype(out ExperimentalBuildNoticePrototype proto)
    {
        proto = default!;
        var noticeId = _cfg.GetCVar(SunriseCCVars.ExperimentalBuildNoticeId);
        if (string.IsNullOrWhiteSpace(noticeId))
            return false;

        if (_prototype.TryIndex(noticeId, out proto!))
            return true;

        Log.Warning($"Configured experimentalBuildNotice prototype '{noticeId}' was not found.");
        return false;
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        _shownThisSession = false;
        _window?.Close();
        _window = null;
    }
}
