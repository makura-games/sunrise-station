using Content.Client.Viewport;
using Content.Shared._Sunrise.Effects;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Client._Sunrise.Effects;

/// <summary>
/// Клиентская система управления универсальным оверлеем расширяющихся волн (<see cref="SunriseExpandingWaveOverlay"/>).
/// </summary>
public sealed partial class SunriseExpandingWaveSystem : SharedSunriseExpandingWaveSystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private Robust.Client.Player.IPlayerManager _player = default!;
    private Robust.Shared.Map.MapId _snapshotMap = Robust.Shared.Map.MapId.Nullspace;

    private SunriseExpandingWaveOverlay? _overlay;
    private bool _overlayAdded;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new SunriseExpandingWaveOverlay();
        _cfg.OnValueChanged(CCVars.ReducedMotion, OnReducedMotionChanged, invokeImmediately: true);

        SubscribeNetworkEvent<SunriseExpandingWaveEvent>(OnExpandingWave);
        SubscribeNetworkEvent<SunriseStopExpandingWaveEvent>(OnStopExpandingWave);
        SubscribeNetworkEvent<SunriseExpandingWaveProgressEvent>(ev => _overlay?.ApplyProgress(ev));
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        _stateManager.OnStateChanged += OnStateChanged;
        _netManager.Disconnect += OnDisconnected;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _cfg.UnsubValueChanged(CCVars.ReducedMotion, OnReducedMotionChanged);
        _stateManager.OnStateChanged -= OnStateChanged;
        _netManager.Disconnect -= OnDisconnected;

        ResetAndRemoveOverlay();
        _overlay?.DisposeShaders();
        _overlay = null;
    }

    private void OnReducedMotionChanged(bool value)
    {
        _overlay?.SetReducedMotion(value);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_netManager.ServerChannel != null && _player.LocalEntity is { } uid &&
            TryComp(uid, out TransformComponent? xform) && xform.MapID != _snapshotMap)
        {
            _snapshotMap = xform.MapID;
            if (_snapshotMap != Robust.Shared.Map.MapId.Nullspace)
                RaiseNetworkEvent(new SunriseExpandingWaveSnapshotRequestEvent());
        }

        if (_overlayAdded && _overlay != null && !_overlay.Active)
        {
            _overlayManager.RemoveOverlay(_overlay);
            _overlayAdded = false;
        }
    }

    private void OnExpandingWave(SunriseExpandingWaveEvent ev)
    {
        if (_overlay == null || !float.IsFinite(ev.Epicenter.X) || !float.IsFinite(ev.Epicenter.Y) ||
            !float.IsFinite(ev.StartRadius) || !float.IsFinite(ev.MaxRadius) || !float.IsFinite(ev.Speed) ||
            !float.IsFinite(ev.TrailWidth) || !float.IsFinite(ev.OuterGlow) || !float.IsFinite(ev.Opacity) ||
            !float.IsFinite(ev.ShimmerStrength) || !float.IsFinite(ev.FadeStartRatio))
            return;

        _overlay.AddWave(ev);
        if (_overlay.Active && !_overlayAdded)
        {
            _overlayManager.AddOverlay(_overlay);
            _overlayAdded = true;
        }
    }

    private void OnStopExpandingWave(SunriseStopExpandingWaveEvent ev)
    {
        _overlay?.StopWave(ev.WaveId);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        ResetAndRemoveOverlay();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (args.NewState is not IMainViewportState)
            ResetAndRemoveOverlay();
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        ResetAndRemoveOverlay();
    }

    private void ResetAndRemoveOverlay()
    {
        _snapshotMap = Robust.Shared.Map.MapId.Nullspace;
        if (_overlay == null)
            return;

        _overlay.Reset();
        if (_overlayAdded)
        {
            _overlayManager.RemoveOverlay(_overlay);
            _overlayAdded = false;
        }
    }
}
