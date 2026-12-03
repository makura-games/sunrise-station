using Content.Server._Sunrise.AreaEffects;
using Content.Server._Sunrise.Mech;
using Content.Shared.EntityEffects;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.EntityEffects.Effects.StatusEffects;
using Content.Shared.Whitelist;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared.Bible.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Effects;

/// <summary>
/// Обращает живые силиконы и мехи, наказывает незащищённых врагов базовой реконструкцией.
/// </summary>
public sealed partial class ClockworkReconstructionSystem : EntitySystem
{
    [Dependency] private AreaEffectSystem _areaEffects = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MechConversionSystem _mechConversion = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly HashSet<EntityUid> _targets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<ClockworkReconstructionEvent>(OnReconstruction);
        SubscribeLocalEvent<ClockworkMechComponent, ComponentStartup>(OnMechStartup);
    }

    private void OnReconstruction(ClockworkReconstructionEvent args)
    {
        if (!float.IsFinite(args.Radius) || args.Radius <= 0)
            return;
        _areaEffects.CollectTargets(args.Center, args.Radius, _targets);
        EntityEffect[] penalties =
        [
            new SunriseContentsEffect
            {
                Blacklist = new EntityWhitelist { Components = ["ClockworkCultist", "BibleUser"] },
                Effects = [new SunriseEmpTarget { Energy = args.HumanoidEmpEnergy, Duration = args.HumanoidEmpDuration }],
            },
            new ModifyParalysis { Time = args.HumanoidParalyzeDuration, Type = StatusEffectMetabolismType.Add },
        ];
        foreach (var uid in _targets)
        {
            if (TryComp<MechComponent>(uid, out var mech))
            {
                if (args.ConvertMechs)
                    TryConvertMech((uid, mech), args.Source);
                continue;
            }

            if (HasComp<ClockworkCultistComponent>(uid) ||
                (TryComp<MobStateComponent>(uid, out var state) && _mobState.IsDead(uid, state)))
                continue;

            if (HasComp<BorgChassisComponent>(uid) || HasComp<StationAiCoreComponent>(uid))
            {
                RaiseLocalEvent(new ConvertSiliconToClockworkEvent(uid, args.Source));
                continue;
            }

            if (!HasComp<HumanoidProfileComponent>(uid) || HasComp<BibleUserComponent>(uid))
                continue;

            _effects.TryApplyEffects(uid, penalties, user: args.Source);
        }
    }

    private void OnMechStartup(Entity<ClockworkMechComponent> entity, ref ComponentStartup args)
    {
        // Время обращения задаёт культовый маркер, а конфигурация внешнего вида существует с момента спавна.
        var appearance = EnsureComp<AppearanceComponent>(entity);
        _appearance.SetData(entity, ClockworkMechVisuals.ConversionTime, _timing.CurTime, appearance);
    }

    /// <summary>Применяет общий профиль обращения меха Ратвара.</summary>
    public bool TryConvertMech(Entity<MechComponent?> mech, EntityUid source)
        => _mechConversion.TryConvert(mech, "SunriseClockworkMechConversion");

    public bool CanConvertMech(Entity<MechComponent?> mech, bool quiet = false)
        => _mechConversion.CanConvert(mech, "SunriseClockworkMechConversion", quiet);

}
