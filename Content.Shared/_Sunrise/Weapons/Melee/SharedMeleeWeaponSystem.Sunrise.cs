using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    [Dependency] private SharedMartialPrototypeSystem _martialStyles = default!;
    [Dependency] private SharedCombatContestSystem _contest = default!;
    [Dependency] private PullingSystem _shovePulling = default!;
    [Dependency] private ThrowingSystem _shoveThrowing = default!;

    private bool TryGetDisarmWeapon(EntityUid user, DisarmAttackEvent msg, out EntityUid weaponUid,
        [NotNullWhen(true)] out MeleeWeaponComponent? weapon)
    {
        if (GetEntity(msg.Target) != user)
            return TryGetWeapon(user, out weaponUid, out weapon);

        weaponUid = user;
        weapon = null;
        if (msg.ExpectedItem == null)
            return _hands.GetActiveItem(user) == null && CanSelfDisarm(user) && TryComp(user, out weapon);

        return msg.ExpectedItem is { } expected && TryGetEntity(expected, out var item)
            && _hands.GetActiveItem(user) == item && CanSelfDisarm(user)
            && TryComp(user, out weapon);
    }

    /// <summary>Проверяет доступность сброса предмета из активной руки.</summary>
    protected bool CanSelfDisarm(EntityUid user)
    {
        if (!TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.Active is not { } style)
            return false;

        if (_hands.GetActiveItem(user) is not { } held)
            return _martialStyles.TryGetArt(style, out var art) && art.EmptySelfDisarm;

        return !HasComp<VirtualItemComponent>(held) && (!TryComp<GunComponent>(held, out var gun) || gun.UseKey);
    }

    private bool DoSelfDisarm(EntityUid user, EntityUid source, EntityUid? held)
    {
        if (!CanSelfDisarm(user) || held is { } item && !_hands.TryDrop(user, item))
            return false;

        if (_netMan.IsServer)
            _combatActions.ResolveAction(new(_combatActions.NextId(), user, user, SunriseCombatAction.SelfDisarm, source));

        return true;
    }

    private void ResolveSunriseShove(EntityUid user, EntityUid target, EntityUid source, CombatSnapshot snapshot)
    {
        _combatActions.ResolveAction(new(_combatActions.NextId(), user, target, SunriseCombatAction.Disarm, source,
            Snapshot: snapshot));
    }

    private DisarmedEvent DoSunriseShove(EntityUid user, EntityUid target, EntityUid? held)
    {
        var advantage = _contest.Advantage(user, target);
        var protection = TryComp<DisarmMalusComponent>(held, out var malus)
            ? Math.Clamp(1f - malus.Malus, 0.5f, 1.25f)
            : 1f;
        var fraction = MathF.Min(0.25f, 0.2f * advantage * protection);

        var canThrow = true;
        if (TryComp<PullerComponent>(target, out var puller) && puller.Pulling is { } victim)
        {
            if (victim == user || !TryComp<PullableComponent>(victim, out var pulled)
                || !_shovePulling.TryStopPull(victim, pulled, target))
                canThrow = false;
        }

        var direction = TransformSystem.GetWorldPosition(target) - TransformSystem.GetWorldPosition(user);
        if (canThrow && direction.LengthSquared() > 0.0001f && !_shovePulling.IsPulled(target)
            && (!TryComp<BuckleComponent>(target, out var buckle) || !buckle.Buckled))
        {
            if (_shoveThrowing.TryThrow(target, direction.Normalized() * (0.65f * advantage), 4f, user,
                    pushbackRatio: 0f, compensateFriction: true, recoil: false, animated: false, playSound: false, doSpin: false)
                && TryComp<ThrownItemComponent>(target, out var thrown))
            {
                thrown.SunriseCombatImpact = true;
                Dirty(target, thrown);
            }
        }

        TryComp<StaminaComponent>(target, out var stamina);
        var wasCritical = stamina?.Critical == true;
        if (stamina is { Critical: false })
            _stamina.TakeStaminaDamage(target, fraction * stamina.CritThreshold, stamina, source: user);

        // Событие уведомляет обучение и NPC. Руки и выносливость повторно его не обрабатывают.
        return new DisarmedEvent(target, user, fraction)
        {
            Handled = true,
            PopupPrefix = "disarm-action-shove-",
            IsStunned = !wasCritical && stamina?.Critical == true,
        };
    }
}
