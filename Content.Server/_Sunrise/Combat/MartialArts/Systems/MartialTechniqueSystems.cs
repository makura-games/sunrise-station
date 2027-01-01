using System.Numerics;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Flip;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Использует снимок до удара, даже если его базовый урон уже повалил цель.</summary>
public abstract partial class MartialTechniqueSystem<T> : EntityEffectSystem<MobStateComponent, T>
    where T : EntityEffectBase<T>
{
    protected override void Effect(Entity<MobStateComponent> target, ref EntityEffectEvent<T> args)
    {
        if (args.User is not { } user || !TryComp<MartialRuntimeComponent>(user, out var runtime)
            || runtime.History.Count == 0 || runtime.History[^1].Target != target.Owner)
            return;

        Apply(target.Owner, runtime.History[^1], args.Effect, runtime);
    }

    protected abstract void Apply(EntityUid target, MartialActionContext input, T effect, MartialRuntimeComponent runtime);

    protected static float Power(MartialActionContext input)
        => Math.Clamp(input.UserState.Speed * 0.6f, 1f, 4f);
}

public sealed partial class MartialImpactSystem : MartialTechniqueSystem<MartialImpact>
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private MobThresholdSystem _threshold = default!;
    [Dependency] private StatusEffectsSystem _statuses = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IRobustRandom _random = default!;

    protected override void Apply(EntityUid target, MartialActionContext input, MartialImpact effect, MartialRuntimeComponent runtime)
    {
        var user = input.User;
        if (effect.Down is { } down && input.TargetState?.Down != down
            || effect.Gloved is { } gloved && gloved != (input.Source != user)
            || effect.Ambush && input.Wide)
            return;

        var scale = effect.ScaleBySpeed ? Power(input) : 1f;
        var multiplier = effect.DoubleOnSurprise && runtime.SurpriseOpener ? 2f : 1f;
        if (effect.ScaleByPower && runtime.PowerEnds > input.Time)
            multiplier *= runtime.Power;

        var blunt = effect.Blunt * scale * multiplier;
        var slash = effect.Slash * multiplier;
        if (effect.Ambush)
        {
            if (input.Cutting)
                blunt = 0;
            else
                slash = 0;
        }

        if (effect.Increment > 0)
        {
            slash += runtime.Repetitions++ * effect.Increment;
            var prone = input.TargetState?.Down == true;
            var cry = prone
                ? (_random.Prob(0.5f) ? "sunrise-carp-cry-down-1" : "sunrise-carp-cry-down-2")
                : (_random.Prob(0.5f) ? "sunrise-carp-cry-up-1" : "sunrise-carp-cry-up-2");
            _chat.TrySendInGameICMessage(user, Loc.GetString(cry), InGameICChatType.Speak, true);
        }

        if (effect.Lethal && _threshold.TryGetDeadThreshold(target, out var threshold))
            blunt = threshold.Value.Float();

        if (blunt > 0 || slash > 0)
        {
            var damage = new DamageSpecifier();
            if (blunt > 0)
                damage.DamageDict["Blunt"] = FixedPoint2.New(blunt);
            if (slash > 0)
                damage.DamageDict["Slash"] = FixedPoint2.New(slash);
            _damage.ChangeDamage(target, damage, ignoreResistances: effect.Lethal, origin: user,
                ignoreVariance: true, armorPenetration: effect.Ambush ? -2.5f : 0f);
        }

        if (effect.SleepExhausted > 0 && input.TargetState is { Exhausted: true })
            _statuses.TryUpdateStatusEffectDuration(target, "StatusEffectForcedSleeping", TimeSpan.FromSeconds(effect.SleepExhausted));
        if (effect.Stamina > 0 && !input.Cutting)
            _stamina.TakeStaminaDamage(target, effect.Stamina, source: user);
        if (effect.Recover > 0)
            _stamina.TakeStaminaDamage(user, -effect.Recover, source: user, visual: false);
        if (effect.Haste > 0)
            _statuses.TrySetStatusEffectDuration(user, "SunriseMartialHaste", TimeSpan.FromSeconds(effect.Haste));
        if (effect.Knockdown > 0)
        {
            var duration = TimeSpan.FromSeconds(effect.Knockdown * scale);
            if (effect.Drop && HasComp<KnockedDownComponent>(target))
            {
                var drop = new DropHandItemsEvent();
                RaiseLocalEvent(target, ref drop);
            }
            if (_stun.TryKnockdown(target, duration, drop: effect.Drop, force: true) && effect.Expose)
                _statuses.TrySetStatusEffectDuration(target, "SunriseMartialExposed", duration);
        }
        if (effect.Paralyze > 0)
            _stun.TryUpdateParalyzeDuration(target, TimeSpan.FromSeconds(effect.Paralyze));
        if (effect.Stun <= 0)
            return;

        var seconds = effect.Stun;
        if (effect.LimitToKnockdown)
        {
            if (!TryComp<KnockedDownComponent>(target, out var knockdown))
                return;
            seconds = Math.Min(seconds, (float) (knockdown.NextUpdate - input.Time).TotalSeconds);
        }
        if (seconds > 0)
            _stun.TryUpdateStunDuration(target, TimeSpan.FromSeconds(seconds));
    }
}

public sealed partial class MartialManeuverSystem : MartialTechniqueSystem<MartialManeuver>
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedFlipSystem _flip = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedGrabSystem _grab = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private IGameTiming _timing = default!;

    protected override void Apply(EntityUid target, MartialActionContext input, MartialManeuver effect, MartialRuntimeComponent runtime)
    {
        var user = input.User;
        if (effect.Disarm && _hands.GetActiveItem(target) is { } item && !HasComp<VirtualItemComponent>(item))
        {
            if (_hands.TryDrop(target, item, checkActionBlocker: false) && effect.Take)
                _hands.TryPickupAnyHand(user, item);
        }

        if (effect.Stand)
        {
            if (HasComp<KnockedDownComponent>(user))
            {
                _stun.CancelKnockdownDoAfter(user);
                RemComp<KnockedDownComponent>(user);
            }
            _standing.Stand(user);
        }

        if (effect.NextAttack != 1 && TryComp<MeleeWeaponComponent>(input.Source, out var weapon)
            && weapon.NextAttack > _timing.CurTime)
        {
            weapon.NextAttack = _timing.CurTime + (weapon.NextAttack - _timing.CurTime) * effect.NextAttack;
            DirtyField(input.Source, weapon, nameof(MeleeWeaponComponent.NextAttack));
        }

        if (effect.Flip)
            _flip.TryFlip(user);
        if (effect.Distance <= 0 || input.TargetState is not { } victim)
            return;

        var direction = victim.Position.Position - input.UserState.Position.Position;
        if (direction.LengthSquared() < 0.0001f)
            direction = input.UserState.Facing;
        var distance = effect.Distance * (effect.ScaleBySpeed ? Power(input) : 1);
        if (direction.LengthSquared() < 0.0001f)
            return;

        // Толчок уже запустил полёт. Меняем его дальность и скорость без второго импульса.
        if (TryComp<ThrownItemComponent>(target, out var flight) && flight.Thrower == user
            && flight.SunriseCombatImpact && flight.ThrownTime == input.Time && !flight.Landed)
        {
            _physics.SetLinearVelocity(target, direction.Normalized() * effect.Speed);
            flight.LandTime = input.Time + TimeSpan.FromSeconds(distance / effect.Speed);
            Dirty(target, flight);
            return;
        }

        _grab.TryCombatThrow(user, target, direction.Normalized() * distance,
            new(distance, effect.Speed, RequireGrab: false, CheckGrabProtection: false));
    }
}

public sealed partial class MartialSlowSystem : MartialTechniqueSystem<MartialSlow>
{
    [Dependency] private MovementModStatusSystem _movement = default!;
    [Dependency] private StatusEffectsSystem _statuses = default!;

    protected override void Apply(EntityUid target, MartialActionContext input, MartialSlow effect, MartialRuntimeComponent runtime)
    {
        var power = effect.ScaleBySpeed ? Power(input) : 1f;
        var duration = effect.Duration * power;
        if (effect.Silence > 0 && input.TargetState is { } victim)
        {
            var delta = victim.Position.Position - input.UserState.Position.Position;
            var behind = delta.LengthSquared() > 0.0001f && Vector2.Dot(delta.Normalized(), victim.Facing) >= MathF.Sqrt(0.5f);
            var factor = behind ? 1.5f : 1;
            duration *= factor;
            _statuses.TrySetStatusEffectDuration(target, "SunriseMartialMuted", TimeSpan.FromSeconds(effect.Silence * factor));
        }
        _movement.TryUpdateMovementSpeedModDuration(target, effect.Status, TimeSpan.FromSeconds(duration), effect.Factor / power);
    }
}
