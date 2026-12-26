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
    private const float ImpulseMirageStrength = 0.30f;
    private const float ImpulseBlurStrength = 0.32f;
    private const float ImpulseEngravingStrength = 0.36f;

    private readonly record struct PhaseProfile(Vector2 Mirage, Vector2 Blur, Vector2 Engraving, Vector2 Vignette, float BreathFrequency);
    private static readonly PhaseProfile ImpendingProfile = new(new(0.30f, 0.46f), new(0.30f, 0.46f), new(0.36f, 0.54f), new(0.30f, 0.42f), 0.85f);
    private static readonly PhaseProfile BreachProfile = new(new(0.52f, 0.92f), new(0.52f, 0.92f), new(0.54f, 0.88f), new(0.42f, 0.66f), 0f);
    private static readonly PhaseProfile PresenceProfile = new(new(0.38f, 0.52f), new(0.38f, 0.52f), new(0.40f, 0.56f), new(0.32f, 0.42f), 0.45f);
    private static readonly PhaseProfile ClimaxProfile = new(new(0.52f, 0.85f), new(0.52f, 0.85f), new(0.48f, 0.76f), new(0.38f, 0.56f), 0f);
    private const float PhaseSmoothingRate = 3f;
    private const float ImpulseSmoothingRate = 8f;
    private const float FadeOutRate = 1.4f;

    // Экран читается без сглаживания: слабее этого сдвиг меньше половины пикселя и картинку не меняет.
    private const float MinVisibleMirage = 0.05f;
    private const float BlurFloorThreshold = 0.55f;
    private const float SmearStepPixels = 2.2f;
    private const float EchoOffsetPixels = 6.5f;

    private static readonly ProtoId<ShaderPrototype> ApocalypseShader = "SunriseClockworkApocalypse";

    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IGameTiming _timing = default!;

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
            var fadeStep = dt * FadeOutRate;

            if (impulseSwell > 0.001f)
            {
                var smoothImpulse = Math.Clamp(dt * ImpulseSmoothingRate, 0f, 1f);
                _mirageStrength = MathHelper.Lerp(_mirageStrength, impulseSwell * ImpulseMirageStrength, smoothImpulse);
                _blurStrength = MathHelper.Lerp(_blurStrength, impulseSwell * ImpulseBlurStrength, smoothImpulse);
                _engravingStrength = MathHelper.Lerp(_engravingStrength, impulseSwell * ImpulseEngravingStrength, smoothImpulse);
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
                    var breath = 0.5f + 0.5f * MathF.Sin(_phaseClock * ImpendingProfile.BreathFrequency);
                    targetMirage = entry * MathHelper.Lerp(ImpendingProfile.Mirage.X, ImpendingProfile.Mirage.Y, breath);
                    targetBlur = entry * MathHelper.Lerp(ImpendingProfile.Blur.X, ImpendingProfile.Blur.Y, breath);
                    targetEngraving = entry * MathHelper.Lerp(ImpendingProfile.Engraving.X, ImpendingProfile.Engraving.Y, breath);
                    targetVignette = entry * MathHelper.Lerp(ImpendingProfile.Vignette.X, ImpendingProfile.Vignette.Y, breath);
                }
                else
                {
                    // Прорыв (12.5 с): выход на пик миража перед пробуждением Ратвара.
                    targetMirage = MathHelper.Lerp(BreachProfile.Mirage.X, BreachProfile.Mirage.Y, progress);
                    targetBlur = MathHelper.Lerp(BreachProfile.Blur.X, BreachProfile.Blur.Y, progress);
                    targetEngraving = MathHelper.Lerp(BreachProfile.Engraving.X, BreachProfile.Engraving.Y, progress);
                    targetVignette = MathHelper.Lerp(BreachProfile.Vignette.X, BreachProfile.Vignette.Y, progress);
                }
                break;
            }
            case ClockworkWorldShaderPhase.Presence:
            {
                // Присутствие Ратвара (включая PostRound): удерживаем атмосферу до Reset() / None.
                var slowBreath = 0.5f + 0.5f * MathF.Sin(_phaseClock * PresenceProfile.BreathFrequency);
                targetMirage = MathHelper.Lerp(PresenceProfile.Mirage.X, PresenceProfile.Mirage.Y, slowBreath);
                targetBlur = MathHelper.Lerp(PresenceProfile.Blur.X, PresenceProfile.Blur.Y, slowBreath);
                targetEngraving = MathHelper.Lerp(PresenceProfile.Engraving.X, PresenceProfile.Engraving.Y, slowBreath);
                targetVignette = MathHelper.Lerp(PresenceProfile.Vignette.X, PresenceProfile.Vignette.Y, slowBreath);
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

                targetMirage = MathHelper.Lerp(MathHelper.Lerp(ClimaxProfile.Mirage.X, ClimaxProfile.Mirage.Y, rampIn), 0.45f, settleToPresence);
                targetBlur = MathHelper.Lerp(MathHelper.Lerp(ClimaxProfile.Blur.X, ClimaxProfile.Blur.Y, rampIn), 0.45f, settleToPresence);
                targetEngraving = MathHelper.Lerp(MathHelper.Lerp(ClimaxProfile.Engraving.X, ClimaxProfile.Engraving.Y, rampIn), 0.48f, settleToPresence);
                targetVignette = MathHelper.Lerp(MathHelper.Lerp(ClimaxProfile.Vignette.X, ClimaxProfile.Vignette.Y, rampIn), 0.38f, settleToPresence);
                break;
            }
        }

        if (impulseSwell > 0.001f)
        {
            targetMirage = Math.Clamp(targetMirage + impulseSwell * ImpulseMirageStrength, 0f, 1.0f);
            targetBlur = Math.Clamp(targetBlur + impulseSwell * ImpulseBlurStrength, 0f, 1.0f);
            targetEngraving = Math.Clamp(targetEngraving + impulseSwell * ImpulseEngravingStrength, 0f, 1.0f);
        }

        var smooth = Math.Clamp(dt * PhaseSmoothingRate, 0f, 1f);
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
            SetMirageParameters(
                _shader,
                (Vector2) args.Viewport.Size,
                effectiveReducedMotion ? 0f : effectiveMirage,
                effectiveReducedMotion ? 0f : effectiveBlur,
                effectiveEngraving);
            _shader.SetParameter("vignetteStrength", effectiveVignette);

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

    /// <summary>
    /// Считает волну миража один раз за кадр вместо каждого пикселя экрана.
    /// Большую часть цикла фокус чёткий, и тогда шейдер не тратит чтения экрана на размытие и эхо.
    /// </summary>
    private void SetMirageParameters(ShaderInstance shader, Vector2 screenSize, float mirage, float blur, float engraving)
    {
        var time = (float) _timing.RealTime.TotalSeconds;
        var pulse1 = MathF.Pow(0.5f + 0.5f * MathF.Sin(time * 1.15f), 4f);
        var pulse2 = MathF.Pow(0.5f + 0.5f * MathF.Sin(time * 0.72f + 1.9f), 5f);
        var wave = Math.Clamp(pulse1 * 0.85f + pulse2 * 0.55f, 0f, 1f);
        var floor = Math.Max(0f, blur - BlurFloorThreshold) * 0.35f;

        var smear = Math.Clamp(blur * MathHelper.Lerp(floor, 1f, wave), 0f, 1f);
        var echo = Math.Clamp(mirage * MathHelper.Lerp(floor * 0.5f, 1f, wave), 0f, 1f);

        var (sin, cos) = MathF.SinCos(time * 0.42f);
        var direction = new Vector2(cos, sin);
        var echoDirection = direction * 0.85f + new Vector2(-sin, cos) * 0.52f;

        shader.SetParameter("smearStep", smear > MinVisibleMirage
            ? direction * (smear * SmearStepPixels) / screenSize
            : Vector2.Zero);
        shader.SetParameter("echoOffset", echoDirection * (echo * EchoOffsetPixels) / screenSize);
        shader.SetParameter("echoMix", echo > MinVisibleMirage ? echo * 0.32f : 0f);
        shader.SetParameter("engravingStrength", engraving * MathHelper.Lerp(0.85f, 0.60f, smear));
    }
}
