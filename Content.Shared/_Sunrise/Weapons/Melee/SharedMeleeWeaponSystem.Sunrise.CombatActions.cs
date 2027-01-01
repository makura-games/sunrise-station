using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared.Damage;
using Content.Shared.Execution;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee.Events;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    // Номер атаки и выбранная цель живут только до завершения этого удара.
    [Dependency] private SharedCombatActionSystem _combatActions = default!;

    private struct CombatHit
    {
        public long Id;
        public bool Unarmed;
        public EntityUid? Target;
        public CombatSnapshot? Snapshot;
        public List<(EntityUid Target, CombatSnapshot Snapshot)>? Snapshots;
        public bool DealtDamage;
        public bool TargetsChecked;

        public void RecordDamage(EntityUid target, DamageSpecifier result)
        {
            if (Target == target)
                DealtDamage = result.GetTotal() > FixedPoint2.Zero;
        }
    }

    private CombatHit RaiseCombatHit(MeleeHitEvent hit)
    {
        var attack = new CombatHit();
        if (_netMan.IsServer && hit.HitEntities.Count > 0)
        {
            attack.Unarmed = hit.Weapon == hit.User ||
                TryComp<MeleeWeaponComponent>(hit.Weapon, out var weapon) && weapon.MustBeEquippedToUse;
            if (hit.Direction == null)
                attack.Snapshot = _combatActions.Capture(hit.User, hit.HitEntities[0]);
            else
            {
                attack.Snapshots = new(hit.HitEntities.Count);
                foreach (var target in hit.HitEntities)
                    attack.Snapshots.Add((target, _combatActions.Capture(hit.User, target)));
            }
        }

        RaiseLocalEvent(hit.Weapon, hit);

        // До расчёта урона уже известны промахи и финишеры об окружение.
        if (hit.Handled || hit.HitEntities.Count == 0)
            FinishCombatHit(hit, default, missed: hit.HitEntities.Count == 0);

        return attack;
    }

    private void PrepareWideCombatTargets(MeleeHitEvent hit, List<EntityUid> targets, EntityUid weapon,
        MeleeWeaponComponent component, ref CombatHit attack)
    {
        if (_netMan.IsClient || targets.Count < 2)
            return;

        var active = HasActiveStyle(hit.User);
        foreach (var target in targets)
        {
            if (active)
                break;
            active = HasActiveStyle(target);
        }
        if (!active)
            return;

        // Сохраняем порядок обработки и исключаем запрещённые попадания до выбора цели.
        for (var i = targets.Count - 1; i >= 0; i--)
        {
            var target = targets[i];
            if (!Blocker.CanAttack(hit.User, target, (weapon, component)))
            {
                targets.RemoveAt(i);
                continue;
            }

            if (IsCombatTarget(hit, target, attack.Unarmed) && (attack.Target == null || IsPreferredCombatTarget(target, attack.Target.Value, attack)))
                attack.Target = target;
        }

        attack.TargetsChecked = true;
    }

    /// <summary>Проверяет, есть ли у персонажа активный стиль боя.</summary>
    protected bool HasActiveStyle(EntityUid uid)
        => TryComp<MartialKnowledgeComponent>(uid, out var knowledge) && knowledge.Active != null;

    private bool IsCombatTarget(MeleeHitEvent hit, EntityUid target, bool unarmed)
        => hit.SunriseFinisherTarget == null && hit.User != target
            && (!unarmed || HasComp<MobStateComponent>(target))
            && !(TryComp<ExecutionComponent>(hit.Weapon, out var execution) && execution.Executing);

    private void BeforeCombatDamage(MeleeHitEvent hit, EntityUid target, ref CombatHit attack, ref DamageSpecifier damage)
    {
        if (_netMan.IsClient || !IsCombatTarget(hit, target, attack.Unarmed))
            return;

        if (attack.Id == 0)
            attack.Id = _combatActions.NextId();
        if (!attack.TargetsChecked && (attack.Target == null || hit.Direction != null && IsPreferredCombatTarget(target, attack.Target.Value, attack)))
            attack.Target = target;

        if (attack.Target == target)
        {
            attack.Snapshot = GetSnapshot(attack, target) ?? _combatActions.Capture(hit.User, target);
            attack.DealtDamage = false;
        }

        var before = new SunriseBeforeMeleeDamageEvent(attack.Id, hit.User, target, hit.Weapon,
            hit.Direction != null, damage, attack.Unarmed, GetSnapshot(attack, target), attack.Target == target);
        RaiseLocalEvent(hit.User, ref before);
        damage = before.Damage;
    }

    private void FinishSecondaryHit(MeleeHitEvent hit, EntityUid target, CombatHit attack, DamageSpecifier result)
    {
        if (!attack.TargetsChecked || attack.Id == 0 || target == attack.Target || !HasActiveStyle(target)
            || !IsCombatTarget(hit, target, attack.Unarmed) || GetSnapshot(attack, target) is not { } snapshot)
            return;

        var ev = new SunriseSecondaryHitEvent(attack.Id, hit.User, hit.Weapon, snapshot, result.GetTotal() > FixedPoint2.Zero);
        RaiseLocalEvent(target, ref ev);
    }

    private static CombatSnapshot? GetSnapshot(CombatHit attack, EntityUid target)
    {
        if (attack.Snapshots == null)
            return attack.Snapshot;

        foreach (var (candidate, snapshot) in attack.Snapshots)
        {
            if (candidate == target)
                return snapshot;
        }

        return null;
    }

    private bool IsPreferredCombatTarget(EntityUid candidate, EntityUid current, CombatHit attack)
    {
        var candidateIsMob = HasComp<MobStateComponent>(candidate);
        var currentIsMob = HasComp<MobStateComponent>(current);
        if (candidateIsMob != currentIsMob)
            return candidateIsMob;

        var candidateSnapshot = GetSnapshot(attack, candidate);
        var currentSnapshot = GetSnapshot(attack, current);
        if (candidateSnapshot is { } candidateState && candidateState.Target is { } candidateTarget
            && currentSnapshot is { } currentState && currentState.Target is { } currentTarget
            && candidateState.User.Position.MapId == candidateTarget.Position.MapId
            && currentState.User.Position.MapId == currentTarget.Position.MapId)
        {
            var userPosition = candidateState.User.Position.Position;
            var candidateDistance = Vector2.DistanceSquared(userPosition, candidateTarget.Position.Position);
            var currentDistance = Vector2.DistanceSquared(userPosition, currentTarget.Position.Position);
            if (candidateDistance != currentDistance)
                return candidateDistance < currentDistance;
        }

        return candidate.CompareTo(current) < 0;
    }

    private void FinishCombatHit(MeleeHitEvent hit, CombatHit attack, bool missed = false)
    {
        if (_netMan.IsClient || TryComp<ExecutionComponent>(hit.Weapon, out var execution) && execution.Executing)
            return;

        var target = hit.SunriseFinisherTarget ?? attack.Target;
        SunriseCombatAction action;
        if (hit.SunriseFinisherTarget != null)
            action = SunriseCombatAction.Finisher;
        else if (hit.Handled)
            return;
        else if (attack.Target != null)
            action = attack.Unarmed ? SunriseCombatAction.UnarmedHit : SunriseCombatAction.WeaponHit;
        else if (missed)
            action = SunriseCombatAction.Miss;
        else
            return;

        _combatActions.ResolveAction(new(attack.Id == 0 ? _combatActions.NextId() : attack.Id,
            hit.User, target, action, hit.Weapon, hit.Direction != null,
            Snapshot: attack.Snapshot, DealtDamage: attack.DealtDamage));
    }
}
