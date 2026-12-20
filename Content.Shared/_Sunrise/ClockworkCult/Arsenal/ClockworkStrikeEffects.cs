using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Actions;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Humanoid;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

/// <summary>Баклер выбирает ровно один эффект на удар.</summary>
public sealed partial class SunriseClockworkPushoff : EntityEffectBase<SunriseClockworkPushoff>
{
    [DataField(required: true)]
    public float StunChance;

    [DataField(required: true)]
    public TimeSpan StunDuration;

    [DataField(required: true)]
    public TimeSpan ConfusionDuration;

    [DataField]
    public EntProtoId ConfusionEffect = "StatusEffectConfusion";

    [DataField(required: true)]
    public EntityEffect[] Knockback = [];
}

public sealed partial class ClockworkPushoffSystem : EntityEffectSystem<MetaDataComponent, SunriseClockworkPushoff>
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseClockworkPushoff> args)
    {
        if (_net.IsClient)
            return;

        if (_random.Prob(args.Effect.StunChance))
        {
            _stun.TryUpdateStunDuration(entity.Owner, args.Effect.StunDuration);
            return;
        }

        _effects.ApplyEffects(entity.Owner, args.Effect.Knockback, args.Scale, args.User);
        if (HasComp<BloodstreamComponent>(entity) && !HasComp<BorgChassisComponent>(entity) &&
            !HasComp<SiliconLawBoundComponent>(entity))
            _status.TryAddStatusEffectDuration(entity.Owner, args.Effect.ConfusionEffect, args.Effect.ConfusionDuration);
    }
}

/// <summary>Сокрушение молотом зависит от устройства тела жертвы.</summary>
public sealed partial class SunriseClockworkCrush : EntityEffectBase<SunriseClockworkCrush>
{
    [DataField(required: true)]
    public int Damage;

    [DataField]
    public ProtoId<DamageTypePrototype> DamageType = "Blunt";

    [DataField(required: true)]
    public float EmpEnergy;

    [DataField(required: true)]
    public TimeSpan Duration;
}

public sealed partial class ClockworkCrushSystem : EntityEffectSystem<MetaDataComponent, SunriseClockworkCrush>
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBorgSystem _borg = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseClockworkCrush> args)
    {
        if (_net.IsClient)
            return;

        var target = entity.Owner;
        if (TryComp<BorgChassisComponent>(target, out var chassis) &&
            chassis.SelectedModule is { } selected &&
            TryComp<SelectableBorgModuleComponent>(selected, out var module) &&
            module.ModuleSwapActionEntity is { } action)
        {
            _actions.SetIfBiggerCooldown(action, args.Effect.Duration);
            _borg.UnselectModule((target, chassis));
            return;
        }

        var humanoid = HasComp<HumanoidProfileComponent>(target);
        _damage.ChangeDamage(target, new DamageSpecifier { DamageDict = { [args.Effect.DamageType] = args.Effect.Damage } },
            origin: args.User);
        if (!humanoid)
            _effects.ApplyEffect(target, SunriseEmpTarget.WithContents(args.Effect.EmpEnergy, args.Effect.Duration), user: args.User);
    }
}
