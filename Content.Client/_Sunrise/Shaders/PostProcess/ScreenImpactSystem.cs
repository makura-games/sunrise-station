using System.Numerics;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Короткие экранные эффекты от урона и взрывов: расслоение цветов, вспышка и ударная волна.
/// </summary>
public sealed partial class ScreenImpactSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>
    /// Секунды, за которые расслоение цветов гаснет примерно до трети.
    /// </summary>
    private const float AberrationFade = 0.35f;

    /// <summary>
    /// Секунды, за которые вспышка гаснет примерно до трети.
    /// </summary>
    private const float FlashFade = 0.15f;

    /// <summary>
    /// Урон за один удар, дающий полное расслоение цветов.
    /// </summary>
    private const float FullDamage = 30f;

    /// <summary>
    /// Должно совпадать с числом uniform-волн в screen_postprocess.swsl.
    /// </summary>
    public const int MaxWaves = 4;

    /// <summary>
    /// Скорость фронта ударной волны, тайлов в секунду.
    /// </summary>
    private const float WaveSpeed = 16f;

    // После вселения в тело первое состояние урона приходит как изменение, его нельзя считать ударом.
    private static readonly TimeSpan AttachGrace = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Каждая волна: центр в мире (X, Y), пройденное фронтом расстояние в тайлах (Z) и сила изгиба (W).
    /// Сила уже учитывает настройку игрока и равна 0 у пустых слотов.
    /// </summary>
    public readonly Vector4[] Waves = new Vector4[MaxWaves];

    public bool HasWaves { get; private set; }

    public float Aberration { get; private set; }
    public float Flash { get; private set; }
    public Vector3 FlashColor { get; private set; } = Vector3.One;

    private readonly Wave[] _waves = new Wave[MaxWaves];

    private bool _enabled;
    private bool _flashDisabled;
    private bool _reducedMotion;
    private float _strength;
    private EntityUid? _viewer;
    private TimeSpan _ignoreDamageUntil;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DamageableComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<ExplosionVisualsComponent, ComponentStartup>(OnExplosionStartup);

        Subs.CVar(_cfg, SunriseCCVars.ImpactEffects, v => _enabled = v, true);
        Subs.CVar(_cfg, SunriseCCVars.ImpactEffectsStrength, v => _strength = Math.Clamp(v, 0f, 1f), true);
        Subs.CVar(_cfg, CCVars.DisableFlashEffect, OnDisableFlashChanged, true);
        Subs.CVar(_cfg, CCVars.ReducedMotion, OnReducedMotionChanged, true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var viewer = _player.LocalEntity;
        if (viewer != _viewer)
        {
            _viewer = viewer;
            _ignoreDamageUntil = _timing.RealTime + AttachGrace;
            Aberration = 0f;
            Flash = 0f;
        }

        Aberration *= MathF.Exp(-frameTime / AberrationFade);
        Flash *= MathF.Exp(-frameTime / FlashFade);

        if (Aberration < 0.001f)
            Aberration = 0f;

        if (Flash < 0.001f)
            Flash = 0f;
    }

    private void OnDisableFlashChanged(bool disabled)
    {
        _flashDisabled = disabled;
        if (disabled)
            Flash = 0f;
    }

    private void OnReducedMotionChanged(bool reduced)
    {
        _reducedMotion = reduced;
        if (!reduced)
            return;

        Aberration = 0f;
        Array.Clear(_waves);
    }

    private void OnDamageChanged(Entity<DamageableComponent> ent, ref DamageChangedEvent args)
    {
        if (!_enabled
            || ent.Owner != _viewer
            || !args.DamageIncreased
            || args.DamageDelta == null
            || !_timing.IsFirstTimePredicted
            || _timing.RealTime < _ignoreDamageUntil)
        {
            return;
        }

        var damage = args.DamageDelta.GetTotal().Float();
        if (damage <= 0f)
            return;

        Kick(Math.Clamp(damage / FullDamage, 0.15f, 1f), 0f, Vector3.One);
    }

    private void OnExplosionStartup(Entity<ExplosionVisualsComponent> ent, ref ComponentStartup args)
    {
        if (!_enabled)
            return;

        var epicenter = ent.Comp.Epicenter;
        var eye = _eye.CurrentEye;
        if (eye.Position.MapId != epicenter.MapId)
            return;

        var color = Color.White;
        if (_proto.TryIndex<ExplosionPrototype>(ent.Comp.ExplosionType, out var type))
            color = Color.FromSrgb(type.LightColor);

        // Взрыв достаёт примерно на столько тайлов, сколько у него ступеней интенсивности; эффект гаснет к тройному.
        var radius = MathF.Max(ent.Comp.Intensity.Count, 1f);
        var distance = (eye.Position.Position - epicenter.Position).Length();
        var reach = radius * 3f;
        if (distance < reach)
        {
            var amount = Math.Clamp(radius / 8f, 0.25f, 1f) * (1f - distance / reach);
            Kick(amount, amount * 0.6f, new Vector3(color.R, color.G, color.B));
        }

        AddWave(epicenter, radius);
    }

    /// <summary>
    /// Обновляет <see cref="Waves"/> для карты глаза и снимает отыгравшие волны.
    /// </summary>
    public void UpdateWaves(MapId eyeMap)
    {
        var now = _timing.RealTime;
        HasWaves = false;
        for (var i = 0; i < MaxWaves; i++)
        {
            ref var wave = ref _waves[i];
            Waves[i] = Vector4.Zero;
            if (wave.Strength <= 0f)
                continue;

            var travelled = (float) (now - wave.Start).TotalSeconds * WaveSpeed;
            if (travelled >= wave.MaxRadius)
            {
                wave.Strength = 0f;
                continue;
            }

            if (wave.Center.MapId != eyeMap)
                continue;

            var left = 1f - travelled / wave.MaxRadius;
            Waves[i] = new Vector4(wave.Center.Position, travelled, wave.Strength * left * left);
            HasWaves = true;
        }
    }

    private void AddWave(MapCoordinates epicenter, float radius)
    {
        if (_reducedMotion)
            return;

        // Свободный слот, иначе самая старая волна.
        var slot = 0;
        for (var i = 0; i < MaxWaves; i++)
        {
            if (_waves[i].Strength <= 0f)
            {
                slot = i;
                break;
            }

            if (_waves[i].Start < _waves[slot].Start)
                slot = i;
        }

        _waves[slot] = new Wave
        {
            Center = epicenter,
            Start = _timing.RealTime,
            MaxRadius = Math.Clamp(radius * 2.5f, 4f, 40f),
            Strength = Math.Clamp(radius / 6f, 0.35f, 1f) * _strength,
        };
    }

    private void Kick(float aberration, float flash, Vector3 flashColor)
    {
        if (!_reducedMotion)
            Aberration = MathF.Max(Aberration, aberration * _strength);

        if (_flashDisabled)
            return;

        var scaledFlash = flash * _strength;
        if (scaledFlash <= Flash)
            return;

        Flash = scaledFlash;
        FlashColor = flashColor;
    }

    private struct Wave
    {
        public MapCoordinates Center;
        public TimeSpan Start;
        public float MaxRadius;
        public float Strength;
    }
}
