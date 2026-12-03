using System.Numerics;
using Content.Client.Viewport;
using Robust.Client.State;
using Content.Shared._Sunrise.Effects;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Movement.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Effects;

/// <summary>Управляет краткими экранными импульсами и дрожью камеры с учётом доступности.</summary>
public sealed partial class SunriseScreenEffectsSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private EntityQuery<EyeComponent> _eyeQuery = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IStateManager _state = default!;

    private const float ShakeAttackDurationSeconds = 0.08f;
    private static readonly Vector2 ShakePrimaryFrequency = new(29f, 33f);
    private static readonly Vector2 ShakeSecondaryFrequency = new(47f, 53f);
    private const float ShakePrimaryWeight = 0.65f;
    private const float ShakeSecondaryWeight = 0.35f;


    private bool _reducedMotion;
    private float _screenShakeIntensity = 0.5f;
    private SunriseScreenPulseOverlay? _pulse;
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
        _cfg.OnValueChanged(CCVars.ReducedMotion, OnReducedMotion, true);
        _cfg.OnValueChanged(CCVars.ScreenShakeIntensity, OnScreenShakeIntensity, true);
        SubscribeNetworkEvent<SunriseCameraShakeEvent>(OnCameraShakeEvent);
        SubscribeNetworkEvent<SunriseScreenPulseEvent>(OnPulse);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnLocalPlayerDetached);
        SubscribeLocalEvent<EyeComponent, GetEyeOffsetEvent>(OnGetEyeOffset);
        _net.Disconnect += OnDisconnected;
        _state.OnStateChanged += OnStateChanged;
    }

    public override void Shutdown()
    {
        _cfg.UnsubValueChanged(CCVars.ReducedMotion, OnReducedMotion);
        _cfg.UnsubValueChanged(CCVars.ScreenShakeIntensity, OnScreenShakeIntensity);
        _net.Disconnect -= OnDisconnected;
        _state.OnStateChanged -= OnStateChanged;
        Reset();
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pulse != null && (_pulse.Finished || VisualsDisabled))
            ClearPulse();
    }

    private void OnReducedMotion(bool value)
    {
        _reducedMotion = value;
        if (value)
            Reset();
    }

    private void OnScreenShakeIntensity(float value) => _screenShakeIntensity = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

    private bool VisualsDisabled => _reducedMotion || _cfg.GetCVar(CCVars.DisableBlurryVision) ||
        _cfg.GetCVar(CCVars.DisableHeatDistortion) || _cfg.GetCVar(CCVars.DisableSinguloWarp);

    private void OnPulse(SunriseScreenPulseEvent ev)
    {
        if (VisualsDisabled || !float.IsFinite(ev.Duration) || ev.Duration <= 0f || ev.Parameters == null ||
            !_prototypes.TryIndex<ShaderPrototype>(ev.Shader, out var shader))
            return;

        foreach (var value in ev.Parameters.Values)
        {
            if (!float.IsFinite(value))
                return;
        }

        ClearPulse();
        _pulse = new SunriseScreenPulseOverlay(shader, ev);
        _overlayManager.AddOverlay(_pulse);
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
                if (_player.LocalEntity is { } localPlayer && _eyeQuery.TryGetComponent(localPlayer, out var eye))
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

        if (_player.LocalEntity is { } activePlayer && _eyeQuery.TryGetComponent(activePlayer, out var activeEye))
        {
            _shakeAppliedToEye = true;
            _contentEye.UpdateEyeOffset((activePlayer, activeEye));
        }
    }

    private void OnGetEyeOffset(Entity<EyeComponent> ent, ref GetEyeOffsetEvent args)
    {
        if (_currentShakeOffset != Vector2.Zero && ent.Owner == _player.LocalEntity)
            args.Offset += _currentShakeOffset;
    }


    private void OnCameraShakeEvent(SunriseCameraShakeEvent ev)
    {
        if (_reducedMotion || !float.IsFinite(ev.Amplitude) || !float.IsFinite(ev.Duration) ||
            ev.Amplitude <= 0f || ev.Duration <= 0f)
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


    private void OnLocalPlayerDetached(LocalPlayerDetachedEvent args)
    {
        ClearPulse();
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
            Reset();
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args) => Reset();

    private void ClearPulse()
    {
        if (_pulse == null)
            return;
        _overlayManager.RemoveOverlay(_pulse);
        _pulse.Dispose();
        _pulse = null;
    }

    private void Reset()
    {
        ClearPulse();
        _shakeTimeRemaining = 0f;
        _shakeDuration = 0f;
        _shakeAmplitude = 0f;
        _shakePhase = 0f;
        _currentShakeOffset = Vector2.Zero;

        if (_shakeAppliedToEye)
        {
            _shakeAppliedToEye = false;
            if (_player.LocalEntity is { } localPlayer && _eyeQuery.TryGetComponent(localPlayer, out var eye))
                _contentEye.UpdateEyeOffset((localPlayer, eye));
        }


    }
}

