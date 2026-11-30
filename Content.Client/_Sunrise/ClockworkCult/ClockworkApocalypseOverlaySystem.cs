using System.Numerics;
using Content.Client.Viewport;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Movement.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Клиентская система управления экранным оверлеем финальной кульминации Ратвара.
/// Гарантирует снятие оверлея при рестарте раунда, отключении от сервера или выходе в лобби,
/// связывает эффекты оверлея с настройками вкладки «Доступность» и воспроизводит плавную затухающую дрожь камеры.
/// </summary>
public sealed partial class ClockworkApocalypseOverlaySystem : EntitySystem
{
    private const float ShakeAttackDurationSeconds = 0.08f;
    private static readonly Vector2 ShakePrimaryFrequency = new(29f, 33f);
    private static readonly Vector2 ShakeSecondaryFrequency = new(47f, 53f);
    private const float ShakePrimaryWeight = 0.65f;
    private const float ShakeSecondaryWeight = 0.35f;

    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private EntityQuery<EyeComponent> _eyeQuery = default!;

    private ClockworkApocalypseOverlay? _overlay;
    private bool _overlayAdded;

    private bool _reducedMotion;
    private bool _disableBlurryVision;
    private bool _disableHeatDistortion;
    private bool _disableSinguloWarp;
    private float _screenShakeIntensity = 0.5f;

    // Состояние плавной затухающей дрожи камеры через GetEyeOffsetEvent
    private float _shakeTimeRemaining;
    private float _shakeDuration;
    private float _shakeAmplitude;
    private float _shakePhase;
    private Vector2 _currentShakeOffset;
    private bool _shakeAppliedToEye;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new ClockworkApocalypseOverlay();

        _cfg.OnValueChanged(CCVars.ReducedMotion, OnReducedMotionChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.DisableBlurryVision, OnDisableBlurryVisionChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.DisableHeatDistortion, OnDisableHeatDistortionChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.DisableSinguloWarp, OnDisableSinguloWarpChanged, invokeImmediately: true);
        _cfg.OnValueChanged(CCVars.ScreenShakeIntensity, OnScreenShakeIntensityChanged, invokeImmediately: true);

        SubscribeNetworkEvent<ClockworkApocalypseOverlayEvent>(OnApocalypseOverlayEvent);
        SubscribeNetworkEvent<ClockworkShaderImpulseEvent>(OnShaderImpulseEvent);
        SubscribeNetworkEvent<ClockworkCameraShakeEvent>(OnCameraShakeEvent);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnLocalPlayerDetached);
        SubscribeLocalEvent<EyeComponent, GetEyeOffsetEvent>(OnGetEyeOffset);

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
        _cfg.UnsubValueChanged(CCVars.ScreenShakeIntensity, OnScreenShakeIntensityChanged);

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

    private void OnScreenShakeIntensityChanged(float value)
    {
        _screenShakeIntensity = value;
    }

    private void SyncAccessibilityOptions()
    {
        _overlay?.SetAccessibilityOptions(
            _reducedMotion,
            _disableBlurryVision,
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

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_reducedMotion || _screenShakeIntensity <= 0.001f || _shakeTimeRemaining <= 0f || _shakeDuration <= 0.001f)
        {
            if (_shakeAppliedToEye)
            {
                _currentShakeOffset = Vector2.Zero;
                _shakeAppliedToEye = false;
                if (_playerManager.LocalEntity is { } localPlayer && _eyeQuery.TryGetComponent(localPlayer, out var eye))
                    _contentEye.UpdateEyeOffset((localPlayer, eye));
            }

            return;
        }

        _shakeTimeRemaining = Math.Max(0f, _shakeTimeRemaining - frameTime);
        _shakePhase += frameTime;

        var elapsed = _shakeDuration - _shakeTimeRemaining;
        var attack = Math.Clamp(elapsed / ShakeAttackDurationSeconds, 0f, 1f);
        var u = Math.Clamp(_shakeTimeRemaining / _shakeDuration, 0f, 1f);
        var decay = attack * u * u;
        var scale = _shakeAmplitude * decay * _screenShakeIntensity;

        var offsetX = (MathF.Sin(_shakePhase * ShakePrimaryFrequency.X) * ShakePrimaryWeight + MathF.Sin(_shakePhase * ShakeSecondaryFrequency.X + 1.1f) * ShakeSecondaryWeight) * scale;
        var offsetY = (MathF.Cos(_shakePhase * ShakePrimaryFrequency.Y + 0.7f) * ShakePrimaryWeight + MathF.Sin(_shakePhase * ShakeSecondaryFrequency.Y + 2.3f) * ShakeSecondaryWeight) * scale;
        _currentShakeOffset = new Vector2(offsetX, offsetY);

        if (_playerManager.LocalEntity is { } activePlayer && _eyeQuery.TryGetComponent(activePlayer, out var activeEye))
        {
            _shakeAppliedToEye = true;
            _contentEye.UpdateEyeOffset((activePlayer, activeEye));
        }
    }

    private void OnGetEyeOffset(Entity<EyeComponent> ent, ref GetEyeOffsetEvent args)
    {
        if (_currentShakeOffset != Vector2.Zero && ent.Owner == _playerManager.LocalEntity)
            args.Offset += _currentShakeOffset;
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
    }

    private void OnShaderImpulseEvent(ClockworkShaderImpulseEvent ev)
    {
        if (_overlay == null)
            return;

        _overlay.TriggerImpulse(ev.Intensity, ev.Duration);
        EnsureOverlayAdded();
    }

    private void OnCameraShakeEvent(ClockworkCameraShakeEvent ev)
    {
        if (_reducedMotion || ev.Amplitude <= 0f || ev.Duration <= 0f)
            return;

        if (_shakeTimeRemaining > 0f && _shakeDuration > 0.001f)
        {
            var remainingRatio = Math.Clamp(_shakeTimeRemaining / _shakeDuration, 0f, 1f);
            var currentRemainingAmp = _shakeAmplitude * remainingRatio * remainingRatio;
            _shakeAmplitude = MathF.Max(currentRemainingAmp, ev.Amplitude);
            _shakeDuration = MathF.Max(_shakeTimeRemaining, ev.Duration);
            _shakeTimeRemaining = _shakeDuration;
            return;
        }

        _shakeAmplitude = ev.Amplitude;
        _shakeDuration = ev.Duration;
        _shakeTimeRemaining = ev.Duration;
        _shakePhase = 0f;
    }

    private void EnsureOverlayAdded()
    {
        if (_overlay == null || _overlayAdded)
            return;

        _overlayManager.AddOverlay(_overlay);
        _overlayAdded = true;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        ResetAndRemoveOverlay();
    }

    private void OnLocalPlayerDetached(LocalPlayerDetachedEvent args)
    {
        if (!_shakeAppliedToEye)
            return;

        _shakeAppliedToEye = false;
        _currentShakeOffset = Vector2.Zero;

        if (_eyeQuery.TryGetComponent(args.Entity, out var eye))
            _contentEye.UpdateEyeOffset((args.Entity, eye));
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
        _shakeTimeRemaining = 0f;
        _shakeDuration = 0f;
        _shakeAmplitude = 0f;
        _shakePhase = 0f;
        _currentShakeOffset = Vector2.Zero;

        if (_shakeAppliedToEye)
        {
            _shakeAppliedToEye = false;
            if (_playerManager.LocalEntity is { } localPlayer && _eyeQuery.TryGetComponent(localPlayer, out var eye))
                _contentEye.UpdateEyeOffset((localPlayer, eye));
        }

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
