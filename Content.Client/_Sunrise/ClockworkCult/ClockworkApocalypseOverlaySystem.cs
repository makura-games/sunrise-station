using Content.Client._Sunrise.Audio;
using Content.Client.Viewport;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Клиентская система управления экранным оверлеем финальной кульминации Ратвара.
/// Гарантирует снятие оверлея при рестарте раунда, отключении от сервера или выходе в лобби,
/// связывает эффекты оверлея с настройками вкладки «Доступность».
/// </summary>
public sealed partial class ClockworkApocalypseOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AudioModifierSystem _audioModifiers = default!;

    private const string ApocalypseAudioModifierId = "clockwork-apocalypse";

    private ClockworkApocalypseOverlay? _overlay;
    private bool _overlayAdded;
    private ClockworkApocalypseAudioState? _apocalypseAudioState;

    private bool _reducedMotion;
    private bool _disableBlurryVision;
    private bool _disableHeatDistortion;
    private bool _disableSinguloWarp;
    private bool _lowQuality;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new ClockworkApocalypseOverlay();

        _cfg.OnValueChanged(CCVars.ReducedMotion, OnReducedMotionChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.DisableBlurryVision, OnDisableBlurryVisionChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.DisableHeatDistortion, OnDisableHeatDistortionChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.DisableSinguloWarp, OnDisableSinguloWarpChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.ParallaxLowQuality, OnLowQualityChanged, invokeImmediately: true);

        SubscribeNetworkEvent<ClockworkApocalypseOverlayEvent>(OnApocalypseOverlayEvent);
        SubscribeNetworkEvent<ClockworkShaderImpulseEvent>(OnShaderImpulseEvent);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        _stateManager.OnStateChanged += OnStateChanged;
        _netManager.Disconnect += OnDisconnected;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _cfg.UnsubValueChanged(CCVars.ReducedMotion, OnReducedMotionChanged);
        _cfg.UnsubValueChanged(CCVars.DisableBlurryVision, OnDisableBlurryVisionChanged);
        _cfg.UnsubValueChanged(CCVars.DisableHeatDistortion, OnDisableHeatDistortionChanged);
        _cfg.UnsubValueChanged(CCVars.DisableSinguloWarp, OnDisableSinguloWarpChanged);
        _cfg.UnsubValueChanged(CCVars.ParallaxLowQuality, OnLowQualityChanged);

        _stateManager.OnStateChanged -= OnStateChanged;
        _netManager.Disconnect -= OnDisconnected;
        ResetAndRemoveOverlay();
        _overlay?.DisposeShader();
        _overlay = null;
    }

    private void OnReducedMotionChanged(bool value)
    {
        _reducedMotion = value;
        SyncAccessibilityOptions();
    }

    private void OnDisableBlurryVisionChanged(bool value)
    {
        _disableBlurryVision = value;
        SyncAccessibilityOptions();
    }

    private void OnDisableHeatDistortionChanged(bool value)
    {
        _disableHeatDistortion = value;
        SyncAccessibilityOptions();
    }

    private void OnDisableSinguloWarpChanged(bool value)
    {
        _disableSinguloWarp = value;
        SyncAccessibilityOptions();
    }

    private void OnLowQualityChanged(bool value)
    {
        _lowQuality = value;
        SyncAccessibilityOptions();
    }

    private void SyncAccessibilityOptions()
    {
        // Размытие и эхо — самая дорогая часть шейдера, поэтому при низком качестве фона
        // они выключаются вместе с ним. Виньетка и золотые контуры остаются.
        _overlay?.SetAccessibilityOptions(
            _reducedMotion,
            _disableBlurryVision || _lowQuality,
            _disableHeatDistortion,
            _disableSinguloWarp);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_overlayAdded && _overlay != null && !_overlay.Active)
        {
            _overlayManager.RemoveOverlay(_overlay);
            _overlayAdded = false;
        }
    }

    private void OnApocalypseOverlayEvent(ClockworkApocalypseOverlayEvent ev)
    {
        if (_overlay == null)
            return;

        if (ev.Phase == ClockworkWorldShaderPhase.None)
        {
            ResetAndRemoveOverlay();
            return;
        }

        _overlay.SetPhase(ev.Phase, ev.Elapsed, ev.Duration, ev.FlashPeakOffset, ev.Breaching);
        EnsureOverlayAdded();

        _apocalypseAudioState = ev.Phase is ClockworkWorldShaderPhase.Presence or ClockworkWorldShaderPhase.Climax
            ? ev.Audio
            : null;
        SyncAudioModifier();
    }

    private void SyncAudioModifier()
    {
        if (_stateManager.CurrentState is IMainViewportState && _apocalypseAudioState is { } audioState)
        {
            _audioModifiers.SetModifier(
                ApocalypseAudioModifierId,
                AudioModifierEntry.Dynamic(
                    now => new AudioModifierSample(audioState.GetGain(now)),
                    AudioModifierScope.Gameplay,
                    expiresAt: audioState.End));
        }
        else
        {
            _audioModifiers.RemoveModifier(ApocalypseAudioModifierId);
        }
    }

    private void OnShaderImpulseEvent(ClockworkShaderImpulseEvent ev)
    {
        if (_overlay == null)
            return;

        _overlay.TriggerImpulse(ev.Intensity, ev.Duration);
        EnsureOverlayAdded();
    }

    private void EnsureOverlayAdded()
    {
        if (_overlay == null || _overlayAdded || _stateManager.CurrentState is not IMainViewportState)
            return;

        _overlayManager.AddOverlay(_overlay);
        _overlayAdded = true;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        ResetAndRemoveOverlay();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        SyncAudioModifier();
        if (args.NewState is IMainViewportState)
        {
            if (_overlay is { Active: true })
                EnsureOverlayAdded();
        }
        else if (_overlayAdded && _overlay != null)
        {
            _overlayManager.RemoveOverlay(_overlay);
            _overlayAdded = false;
        }
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        ResetAndRemoveOverlay();
    }

    private void ResetAndRemoveOverlay()
    {
        _apocalypseAudioState = null;
        _audioModifiers.RemoveModifier(ApocalypseAudioModifierId);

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
