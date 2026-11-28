using System.Numerics;
using Content.Client.Viewport;
using Content.Shared._Sunrise.ClockworkCult;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Мировой шейдерный оверлей Заводного культа (WorldSpace):
/// полноэкранный постпроцесс с пульсирующим миражом объектов (motion-blur + эхо-шлейф),
/// тёплой бронзовой виньеткой и золотым тиснением по FRAGCOORD.
/// </summary>
public sealed partial class ClockworkApocalypseOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> ApocalypseShader = "SunriseClockworkApocalypse";

    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public bool Active { get; private set; }

    private readonly ShaderInstance? _shader;
    private ClockworkWorldShaderPhase _phase = ClockworkWorldShaderPhase.None;
    private bool _fadingOut;
    private bool _breaching;
    private bool _reducedMotion;
    private bool _disableBlurryVision;
    private bool _disableHeatDistortion;
    private bool _disableSinguloWarp;
    private float _elapsed;
    private float _duration = 15f;
    private float _flashPeakOffset = 8.5f;

    // Плавные параметры постпроцесса по фазам
    private float _mirageStrength;
    private float _blurStrength;
    private float _engravingStrength;
    private float _vignetteStrength;

    // Плавный колоколообразный импульс (~0.7 с) от удара волны или кульминации
    private float _impulseTimer;
    private float _impulseDuration;
    private float _impulseIntensity;

    // Непрерывные часы дыхания атмосферы
    private float _phaseClock;

    public ClockworkApocalypseOverlay()
    {
        IoCManager.InjectDependencies(this);

        if (_prototypeManager.TryIndex(ApocalypseShader, out var shaderProto))
            _shader = shaderProto.InstanceUnique();
    }

    /// <summary>
    /// Освобождает выделенный экземпляр шейдера оверлея.
    /// </summary>
    public void DisposeShader()
    {
        if (_shader != null && !_shader.Disposed)
            _shader.Dispose();
    }

    /// <summary>
    /// Синхронизирует флаги вкладки «Доступность» (ReducedMotion, BlurryVision, HeatDistortion, SinguloWarp).
    /// </summary>
    public void SetAccessibilityOptions(
        bool reducedMotion,
        bool disableBlurryVision,
        bool disableHeatDistortion,
        bool disableSinguloWarp)
    {
        _reducedMotion = reducedMotion;
        _disableBlurryVision = disableBlurryVision;
        _disableHeatDistortion = disableHeatDistortion;
        _disableSinguloWarp = disableSinguloWarp;
    }

    /// <summary>
    /// Переключает фазу мирового шейдера и синхронизирует локальный таймер с сервером.
    /// </summary>
    public void SetPhase(
        ClockworkWorldShaderPhase phase,
        float elapsed,
        float duration,
        float flashPeakOffset,
        bool breaching)
    {
        if (phase == ClockworkWorldShaderPhase.None)
        {
            BeginFadeOut();
            return;
        }

        _phase = phase;
        _elapsed = Math.Max(0f, elapsed);
        _duration = Math.Max(0.2f, duration);
        _flashPeakOffset = Math.Clamp(flashPeakOffset, 0.05f, _duration);
        _breaching = breaching;
        _fadingOut = false;
        Active = true;
    }

    /// <summary>
    /// Запускает один плавный (~0.7 с) всплеск золотой подсветки контуров, марева и мягкого радиального blur.
    /// </summary>
    public void TriggerImpulse(float intensity, float duration)
    {
        _impulseIntensity = Math.Clamp(intensity, 0f, 1.0f);
        _impulseDuration = Math.Max(0.70f, duration);
        _impulseTimer = _impulseDuration;
        Active = true;
    }

    /// <summary>
    /// Переводит оверлей в режим плавного затухания перед полным снятием.
    /// </summary>
    public void BeginFadeOut()
    {
        if (!Active)
            return;

        _phase = ClockworkWorldShaderPhase.None;
        _fadingOut = true;
    }

    /// <summary>
    /// Мгновенно сбрасывает состояние оверлея (при рестарте раунда или выходе в лобби).
    /// </summary>
    public void Reset()
    {
        Active = false;
        _phase = ClockworkWorldShaderPhase.None;
        _fadingOut = false;
        _breaching = false;
        _elapsed = 0f;
        _phaseClock = 0f;
        _mirageStrength = 0f;
        _blurStrength = 0f;
        _engravingStrength = 0f;
        _vignetteStrength = 0f;
        _impulseTimer = 0f;
        _impulseDuration = 0f;
        _impulseIntensity = 0f;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (MathF.Abs(edge1 - edge0) < 0.0001f)
            return x >= edge1 ? 1f : 0f;

        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        if (!Active)
            return;

        var dt = args.DeltaSeconds;
        _phaseClock += dt;

        var impulseSwell = 0f;
        if (_impulseTimer > 0f && _impulseDuration > 0.001f)
        {
            _impulseTimer = Math.Max(0f, _impulseTimer - dt);
            var u = Math.Clamp(1f - (_impulseTimer / _impulseDuration), 0f, 1f);
            impulseSwell = MathF.Sin(u * MathF.PI) * _impulseIntensity;
        }

        if (_fadingOut || _phase == ClockworkWorldShaderPhase.None)
        {
            var fadeStep = dt * 1.4f;

            if (impulseSwell > 0.001f)
            {
                var smoothImpulse = Math.Clamp(dt * 8.0f, 0f, 1f);
                _mirageStrength = MathHelper.Lerp(_mirageStrength, impulseSwell * 0.30f, smoothImpulse);
                _blurStrength = MathHelper.Lerp(_blurStrength, impulseSwell * 0.32f, smoothImpulse);
                _engravingStrength = MathHelper.Lerp(_engravingStrength, impulseSwell * 0.36f, smoothImpulse);
                _vignetteStrength = Math.Max(0f, _vignetteStrength - fadeStep);
                return;
            }

            _mirageStrength = Math.Max(0f, _mirageStrength - fadeStep);
            _blurStrength = Math.Max(0f, _blurStrength - fadeStep);
            _engravingStrength = Math.Max(0f, _engravingStrength - fadeStep);
            _vignetteStrength = Math.Max(0f, _vignetteStrength - fadeStep);

            if (_impulseTimer <= 0f &&
                _mirageStrength <= 0.001f &&
                _blurStrength <= 0.001f &&
                _engravingStrength <= 0.001f &&
                _vignetteStrength <= 0.001f)
            {
                Reset();
            }

            return;
        }

        _elapsed += dt;

        float targetMirage = 0f;
        float targetBlur = 0f;
        float targetEngraving = 0f;
        float targetVignette = 0f;

        switch (_phase)
        {
            case ClockworkWorldShaderPhase.Impending:
            {
                if (_elapsed >= _duration + 10f)
                {
                    _fadingOut = true;
                    return;
                }

                var progress = SmoothStep(0f, 1f, _elapsed / _duration);
                if (!_breaching)
                {
                    // Стадия 3 Ковчега (~60 с): плавное нарастание пульсирующего миража и золотого тиснения.
                    var entry = MathF.Sqrt(progress);
                    var breath = 0.5f + 0.5f * MathF.Sin(_phaseClock * 0.85f);
                    targetMirage = entry * MathHelper.Lerp(0.30f, 0.46f, breath);
                    targetBlur = entry * MathHelper.Lerp(0.30f, 0.46f, breath);
                    targetEngraving = entry * MathHelper.Lerp(0.36f, 0.54f, breath);
                    targetVignette = entry * MathHelper.Lerp(0.30f, 0.42f, breath);
                }
                else
                {
                    // Прорыв (12.5 с): выход на пик миража перед пробуждением Ратвара.
                    targetMirage = MathHelper.Lerp(0.52f, 0.92f, progress);
                    targetBlur = MathHelper.Lerp(0.52f, 0.92f, progress);
                    targetEngraving = MathHelper.Lerp(0.54f, 0.88f, progress);
                    targetVignette = MathHelper.Lerp(0.42f, 0.66f, progress);
                }
                break;
            }
            case ClockworkWorldShaderPhase.Presence:
            {
                // Присутствие Ратвара (включая PostRound): удерживаем атмосферу до Reset() / None.
                var slowBreath = 0.5f + 0.5f * MathF.Sin(_phaseClock * 0.45f);
                targetMirage = MathHelper.Lerp(0.38f, 0.52f, slowBreath);
                targetBlur = MathHelper.Lerp(0.38f, 0.52f, slowBreath);
                targetEngraving = MathHelper.Lerp(0.40f, 0.56f, slowBreath);
                targetVignette = MathHelper.Lerp(0.32f, 0.42f, slowBreath);
                break;
            }
            case ClockworkWorldShaderPhase.Climax:
            {
                // Кульминация: усиление на фоне волны конвертации и плавный переход обратно к уровню Presence.
                var fadeStart = Math.Max(0.5f, _duration - 3.0f);
                var rampIn = SmoothStep(0f, Math.Max(0.5f, _flashPeakOffset), _elapsed);
                var settleToPresence = _elapsed < fadeStart
                    ? 0f
                    : SmoothStep(fadeStart, _duration, _elapsed);

                targetMirage = MathHelper.Lerp(MathHelper.Lerp(0.52f, 0.85f, rampIn), 0.45f, settleToPresence);
                targetBlur = MathHelper.Lerp(MathHelper.Lerp(0.52f, 0.85f, rampIn), 0.45f, settleToPresence);
                targetEngraving = MathHelper.Lerp(MathHelper.Lerp(0.48f, 0.76f, rampIn), 0.48f, settleToPresence);
                targetVignette = MathHelper.Lerp(MathHelper.Lerp(0.38f, 0.56f, rampIn), 0.38f, settleToPresence);
                break;
            }
        }

        if (impulseSwell > 0.001f)
        {
            targetMirage = Math.Clamp(targetMirage + impulseSwell * 0.30f, 0f, 1.0f);
            targetBlur = Math.Clamp(targetBlur + impulseSwell * 0.32f, 0f, 1.0f);
            targetEngraving = Math.Clamp(targetEngraving + impulseSwell * 0.36f, 0f, 1.0f);
        }

        var smooth = Math.Clamp(dt * 3.0f, 0f, 1f);
        _mirageStrength = MathHelper.Lerp(_mirageStrength, targetMirage, smooth);
        _blurStrength = MathHelper.Lerp(_blurStrength, targetBlur, smooth);
        _engravingStrength = MathHelper.Lerp(_engravingStrength, targetEngraving, smooth);
        _vignetteStrength = MathHelper.Lerp(_vignetteStrength, targetVignette, smooth);
    }

    private void GetEffectiveParameters(
        out float mirageStrength,
        out float blurStrength,
        out float engravingStrength,
        out float vignetteStrength,
        out bool effectiveReducedMotion)
    {
        var blurDisabled = _reducedMotion || _disableBlurryVision;
        var mirageDisabled = blurDisabled || _disableHeatDistortion || _disableSinguloWarp;
        effectiveReducedMotion = _reducedMotion;

        mirageStrength = mirageDisabled ? 0f : _mirageStrength;
        blurStrength = blurDisabled ? 0f : _blurStrength;
        engravingStrength = _engravingStrength;
        vignetteStrength = _vignetteStrength;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!Active)
            return false;

        GetEffectiveParameters(out var mirage, out var blur, out var engraving, out var vignette, out _);

        var hasPostProcess = _shader is { Disposed: false } &&
                             (mirage > 0.001f ||
                              blur > 0.001f ||
                              engraving > 0.001f ||
                              vignette > 0.001f);

        if (!hasPostProcess)
            return false;

        if (_stateManager.CurrentState is not IMainViewportState)
            return false;

        return args.Viewport.Eye == _eyeManager.CurrentEye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || _shader is not { Disposed: false } || ScreenTexture == null)
            return;

        GetEffectiveParameters(
            out var effectiveMirage,
            out var effectiveBlur,
            out var effectiveEngraving,
            out var effectiveVignette,
            out var effectiveReducedMotion);

        if (effectiveMirage <= 0.001f &&
            effectiveBlur <= 0.001f &&
            effectiveEngraving <= 0.001f &&
            effectiveVignette <= 0.001f)
        {
            return;
        }

        var handle = args.WorldHandle;
        try
        {
            _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _shader.SetParameter("mirageStrength", effectiveMirage);
            _shader.SetParameter("blurStrength", effectiveBlur);
            _shader.SetParameter("engravingStrength", effectiveEngraving);
            _shader.SetParameter("vignetteStrength", effectiveVignette);
            _shader.SetParameter("reducedMotion", effectiveReducedMotion ? 1.0f : 0.0f);

            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(_shader);
            handle.DrawRect(args.WorldBounds, Color.White);
        }
        finally
        {
            handle.UseShader(null);
            handle.SetTransform(Matrix3x2.Identity);
        }
    }
}
