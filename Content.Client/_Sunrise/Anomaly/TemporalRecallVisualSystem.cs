using Content.Client.Viewport;
using Content.Shared._Sunrise.Anomaly;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Client._Sunrise.Anomaly;

/// <summary>
/// Клиентская система управления оверлеем визуальных эффектов возврата сущностей (<see cref="TemporalRecallOverlay"/>).
/// </summary>
public sealed partial class TemporalRecallVisualSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private TemporalRecallOverlay? _overlay;
    private bool _overlayAdded;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new TemporalRecallOverlay();
        _cfg.OnValueChanged(CCVars.ReducedMotion, OnReducedMotionChanged, invokeImmediately: true);

        SubscribeNetworkEvent<TemporalAnomalyRecallEffectsEvent>(OnRecallEffects);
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

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_overlayAdded && _overlay != null && !_overlay.Active)
        {
            _overlayManager.RemoveOverlay(_overlay);
            _overlayAdded = false;
        }
    }

    private void OnRecallEffects(TemporalAnomalyRecallEffectsEvent ev)
    {
        if (_overlay == null || ev.Effects.Count == 0)
            return;

        _overlay.AddEffects(ev.Effects);
        if (_overlay.Active && !_overlayAdded)
        {
            _overlayManager.AddOverlay(_overlay);
            _overlayAdded = true;
        }
    }

    private void OnReducedMotionChanged(bool value)
    {
        _overlay?.SetReducedMotion(value);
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
