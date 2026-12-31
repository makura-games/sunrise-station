using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Damage;
using Content.Shared.Hands;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Поддерживает состояния выбранной школы и передаёт реакции общему исполнителю.</summary>
public sealed partial class MartialPassiveSystem : EntitySystem
{
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private MartialModifierSystem _modifiers = default!;
    [Dependency] private MartialEvaluationSystem _evaluation = default!;
    [Dependency] private MartialExecutorSystem _executor = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MetaDataComponent, MartialKnowledgeChangedEvent>(OnKnowledgeChanged,
            after: [typeof(MartialModifierSystem), typeof(MartialComboSystem)]);
        SubscribeLocalEvent<MartialKnowledgeComponent, ComponentRemove>(OnRemove);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReload,
            after: [typeof(MartialModifierSystem), typeof(MartialGrantSystem), typeof(MartialComboSystem)]);
        SubscribeLocalEvent<MartialKnowledgeComponent, DidEquipHandEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Hands));
        SubscribeLocalEvent<MartialKnowledgeComponent, DidUnequipHandEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Hands));
        SubscribeLocalEvent<MartialKnowledgeComponent, HandCountChangedEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Hands));
        SubscribeLocalEvent<MartialKnowledgeComponent, DidEquipEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Inventory));
        SubscribeLocalEvent<MartialKnowledgeComponent, DidUnequipEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Inventory));
        SubscribeLocalEvent<MartialKnowledgeComponent, DownedEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Posture));
        SubscribeLocalEvent<MartialKnowledgeComponent, StoodEvent>((uid, comp, _) => Refresh((uid, comp), MartialDependency.Posture));
        SubscribeLocalEvent<TransformComponent, SunriseBeforeMeleeDamageEvent>(OnBefore);
        SubscribeLocalEvent<MartialKnowledgeComponent, SunriseSecondaryHitEvent>(OnSecondaryHit);
        SubscribeLocalEvent<MetaDataComponent, SunriseCombatResolvedEvent>(OnResolved, before: [typeof(MartialInputSystem)]);
    }

    private void OnKnowledgeChanged(Entity<MetaDataComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        if (TryComp<MartialKnowledgeComponent>(ent.Owner, out var knowledge))
            RefreshOwner((ent.Owner, knowledge));
    }

    private void OnRemove(Entity<MartialKnowledgeComponent> ent, ref ComponentRemove args)
    {
        RemComp<MartialPassiveComponent>(ent.Owner);
        if (TryComp<MartialExecutionComponent>(ent.Owner, out var execution))
            execution.Cooldowns.Clear();
    }

    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<MartialArtPrototype>() && !args.WasModified<MartialRulesPrototype>()
            && !args.WasModified<MartialModifierPrototype>() && !args.WasModified<MartialPassivePrototype>()
            && !args.WasModified<MartialEffectSetPrototype>())
            return;

        var query = AllEntityQuery<MartialKnowledgeComponent>();
        while (query.MoveNext(out var uid, out var knowledge))
            RefreshOwner((uid, knowledge));
    }

    private void OnBefore(Entity<TransformComponent> ent, ref SunriseBeforeMeleeDamageEvent args)
    {
        if (ent.Owner != args.User || args.User == args.Target
            || !HasComp<MartialKnowledgeComponent>(args.User) && !HasComp<MartialKnowledgeComponent>(args.Target))
            return;

        DamageSpecifier? packet = args.Damage;
        TryHit(args.ActionId, args.User, args.Target, args.Weapon, args.Wide, false,
            args.Snapshot ?? _actions.Capture(args.User, args.Target), ref packet, args.Primary);
        args.Damage = packet!;
    }

    private void OnSecondaryHit(Entity<MartialKnowledgeComponent> ent, ref SunriseSecondaryHitEvent args)
    {
        DamageSpecifier? packet = null;
        TryHit(args.ActionId, args.User, ent.Owner, args.Weapon, true, args.DealtDamage, args.Snapshot, ref packet, false);
    }

    private void OnResolved(Entity<MetaDataComponent> ent, ref SunriseCombatResolvedEvent args)
    {
        if (ent.Owner != args.User || args.Internal || args.Snapshot is not { } snapshot)
            return;

        DamageSpecifier? packet = null;
        var weapon = args.Weapon ?? args.User;
        if (args.Action == SunriseCombatAction.Miss)
        {
            TryReact(new(args.ActionId, _timing.CurTime, args.User, null, weapon, MartialInput.Miss,
                MartialTrigger.Miss, snapshot.User, null, null, null, args.Wide, false), ref packet);
        }
        else if (args.Action is SunriseCombatAction.UnarmedHit or SunriseCombatAction.WeaponHit
            && args.Target is { } target && target != args.User)
        {
            TryHit(args.ActionId, args.User, target, weapon, args.Wide, args.DealtDamage, snapshot, ref packet);
        }
    }

    private void TryHit(long id, EntityUid user, EntityUid target, EntityUid weapon, bool wide,
        bool dealtDamage, CombatSnapshot snapshot, ref DamageSpecifier? packet, bool primary = true)
    {
        var unarmed = user == weapon;
        var context = new MartialActionContext(id, _timing.CurTime, user, target, weapon,
            unarmed ? MartialInput.Harm : MartialInput.WeaponHit,
            unarmed ? MartialTrigger.UnarmedHit : MartialTrigger.WeaponHit,
            snapshot.User, snapshot.Target, snapshot.Stage, snapshot.Stage, wide, dealtDamage);
        if (primary)
            TryReact(context, ref packet);
        if (snapshot.Target is not { } defender)
            return;

        var stage = defender.HeldTarget == user ? defender.HeldStage : null;
        TryReact(context with
        {
            Trigger = MartialTrigger.IncomingAttack,
            User = target,
            Target = user,
            UserState = defender,
            TargetState = snapshot.User,
            PreviousStage = stage,
            Stage = stage,
        }, ref packet);
    }

    private void TryReact(in MartialActionContext input, ref DamageSpecifier? packet)
    {
        if (!TryComp<MartialKnowledgeComponent>(input.User, out var knowledge) || knowledge.Active is not { } style)
            return;

        var phase = packet == null ? MartialPhase.After : MartialPhase.Before;
        var reactions = _styles.Passives.Reactions(style, input.Trigger, phase);
        for (var i = 0; i < reactions.Count && knowledge.Active == style; i++)
        {
            if (!knowledge.Restricted || !reactions[i].FullOnly)
                _executor.TryReact(reactions[i], input, ref packet);
        }
    }

    private void RefreshOwner(Entity<MartialKnowledgeComponent> ent)
    {
        if (ent.Comp.Active is not { } style || !_styles.TryGetArt(style, out var art)
            || !_mobs.IsAlive(ent.Owner) || art.Passives.Length == 0)
        {
            RemComp<MartialPassiveComponent>(ent.Owner);
            return;
        }

        Refresh(ent, MartialDependency.None);
        var index = _styles.Passives;
        var motion = index.Reactions(style, MartialTrigger.Movement, MartialPhase.After).Count != 0
            || index.Reactions(style, MartialTrigger.Stationary, MartialPhase.After).Count != 0;
        if (!motion && index.States(style, MartialDependency.Poll).Count == 0)
        {
            RemComp<MartialPassiveComponent>(ent.Owner);
            return;
        }

        EnsureComp<MartialPassiveComponent>(ent.Owner).Moving = motion ? IsMoving(ent.Owner, art) : null;
    }

    private void Refresh(Entity<MartialKnowledgeComponent> ent, MartialDependency dependency)
    {
        if (ent.Comp.Active is not { } style || TerminatingOrDeleted(ent.Owner))
            return;
        var states = _styles.Passives.States(style, dependency);
        if (states.Count == 0)
            return;

        var input = new MartialActionContext(0, _timing.CurTime, ent.Owner, null, ent.Owner, default,
            MartialTrigger.StateChanged, _actions.Capture(ent.Owner, null).User, null, null, null, false, false);
        for (var i = 0; i < states.Count; i++)
        {
            var passive = states[i];
            var active = (!ent.Comp.Restricted || !passive.FullOnly) && _evaluation.Matches(passive.Conditions, input);
            var source = new MartialSourceKey(GetNetEntity(ent.Owner), MartialAbilityKind.StatePassive, passive.ID);
            foreach (var id in passive.Modifiers)
            {
                var value = _styles.Catalog.Modifiers[id].Value;
                float? amount = active && _evaluation.TryCalculate(value, input, out var result) ? result : null;
                _modifiers.SetState(ent.Owner, source, style, id, amount);
            }
        }
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<MartialPassiveComponent, MartialKnowledgeComponent>();
        while (query.MoveNext(out var uid, out var observer, out var knowledge))
        {
            if (knowledge.Active is not { } style || !_styles.TryGetArt(style, out var art))
                continue;
            Refresh((uid, knowledge), MartialDependency.Poll);
            if (observer.Moving is not { } previous || IsMoving(uid, art) == previous)
                continue;

            observer.Moving = !previous;
            var trigger = previous ? MartialTrigger.Stationary : MartialTrigger.Movement;
            DamageSpecifier? packet = null;
            TryReact(new(_actions.NextId(), _timing.CurTime, uid, null, uid, default, trigger,
                _actions.Capture(uid, null).User, null, null, null, false, false), ref packet);
        }
    }

    private bool IsMoving(EntityUid user, MartialArtPrototype art)
        => _physics.GetMapLinearVelocity(user).Length() > _styles.Catalog.Rules[art.Rules].StationaryThreshold;
}
