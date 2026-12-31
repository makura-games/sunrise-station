using System.Linq;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Chat;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Планирует и однократно выполняет эффекты приёмов и реакций.</summary>
public sealed partial class MartialExecutorSystem : EntitySystem
{
    [Dependency] private MartialModifierSystem _modifiers = default!;
    [Dependency] private MartialEvaluationSystem _evaluation = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statuses = default!;
    [Dependency] private SharedGrabSystem _grab = default!;
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int MaxResults = 256;

    public override void Initialize()
    {
        base.Initialize();
        InitializeOperations();
        SubscribeLocalEvent<MartialExecutionComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<MartialExecutionComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReload, after: [typeof(SharedMartialPrototypeSystem)]);
        SubscribeLocalEvent<MartialExecutionComponent, MartialKnowledgeChangedEvent>(OnKnowledgeChanged);
        SubscribeLocalEvent<MartialExecutionComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MartialStatusSourceComponent, ComponentShutdown>(OnStatusShutdown);
        SubscribeLocalEvent<MartialStatusSourceComponent, StatusEffectRemovedEvent>(OnStatusRemoved);
    }

    private void OnKnowledgeChanged(Entity<MartialExecutionComponent> ent, ref MartialKnowledgeChangedEvent args)
        => ClearStatuses(ent.Comp, ent.Owner);

    private void OnUnpaused(Entity<MartialExecutionComponent> ent, ref EntityUnpausedEvent args)
    {
        foreach (var key in ent.Comp.Cooldowns.Keys)
            ent.Comp.Cooldowns[key] += args.PausedTime;
    }

    private void OnMindRemoved(Entity<MartialExecutionComponent> ent, ref MindRemovedMessage args)
    {
        ent.Comp.Cooldowns.Clear();
        ClearStatuses(ent.Comp);
    }

    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<MartialPassivePrototype>() && !args.WasModified<MartialArtPrototype>()
            && !args.WasModified<MartialMovePrototype>())
            return;

        var query = AllEntityQuery<MartialExecutionComponent>();
        while (query.MoveNext(out var uid, out var execution))
            ClearStatuses(execution, uid);
    }

    private void OnShutdown(Entity<MartialExecutionComponent> ent, ref ComponentShutdown args)
        => ClearStatuses(ent.Comp);

    private void OnStatusShutdown(Entity<MartialStatusSourceComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<MartialExecutionComponent>(ent.Comp.User, out var execution))
            execution.Statuses.Remove(ent.Owner);
    }

    private void OnStatusRemoved(Entity<MartialStatusSourceComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (TryComp<MartialExecutionComponent>(ent.Comp.User, out var execution))
            execution.Statuses.Remove(ent.Owner);

        if (ent.Comp.WakeOnRemoval && !TerminatingOrDeleted(args.Target))
            _sleeping.TryWaking(args.Target);
    }

    /// <summary>
    /// Проверяет доступ, условия и ресурсы, затем исполняет неизменяемый план.
    /// Повтор той же пары ActionId/Move возвращает сохранённый результат без побочных эффектов.
    /// Partial расходует серию и откат: уже выполненные операции нельзя безопасно отменить.
    /// </summary>
    public MartialExecutionResult TryExecute(MartialMovePrototype move, in MartialActionContext input, float power = 1)
    {
        DamageSpecifier? packet = null;
        return TryExecute(input, move, null, power, ref packet);
    }

    internal void TryReact(MartialPassivePrototype passive, in MartialActionContext input, ref DamageSpecifier? packet)
    {
        if (CanReact(passive, input, packet))
            TryExecute(input, null, passive, 1, ref packet);
    }

    private bool CanReact(MartialPassivePrototype passive, in MartialActionContext input, DamageSpecifier? packet)
        => (passive.Phase == MartialPhase.Before) == (packet != null)
            && _styles.CanUsePassive(input.User, passive.ID) && _mobs.IsAlive(input.User)
            && (input.Target is not { } target || !TerminatingOrDeleted(target) && (passive.AllowDead || !_mobs.IsDead(target)))
            && _evaluation.Matches(passive.Conditions, input);

    private MartialExecutionResult TryExecute(in MartialActionContext input, MartialMovePrototype? move,
        MartialPassivePrototype? passive, float power, ref DamageSpecifier? packet)
    {
        if (TerminatingOrDeleted(input.User) || !TryComp<MartialKnowledgeComponent>(input.User, out var knowledge)
            || knowledge.Active is not { } style)
            return MartialExecutionResult.Rejected;

        var kind = passive == null ? MartialAbilityKind.Move : MartialAbilityKind.ReactivePassive;
        var key = new MartialExecutionKey(input.ActionId, kind, passive?.ID ?? move!.ID, style);
        var execution = EnsureComp<MartialExecutionComponent>(input.User);
        if (execution.Results.TryGetValue(key, out var previous))
            return previous;
        if (input.ActionId <= execution.RetiredActionId)
            return MartialExecutionResult.Rejected;

        // Ключ резервируется до вероятности, случайных формул и любых вложенных событий.
        execution.Results[key] = MartialExecutionResult.InProgress;
        try
        {
            var source = new MartialSourceKey(GetNetEntity(input.User), kind, key.Ability);
            ExecutionPlan plan;
            if (passive != null)
            {
                if (execution.Cooldowns.GetValueOrDefault((style, passive.ID)) > _timing.CurTime
                    || passive.Chance <= 0 || passive.Chance < 1 && !_random.Prob(passive.Chance))
                    return execution.Results[key] = MartialExecutionResult.Rejected;

                plan = new() { Source = source, Packet = packet == null ? null : new DamageSpecifier(packet) };
                if (!PrepareEffects(passive.Effects, input, style, plan, 1) || plan.Budget.Exceeded)
                    return execution.Results[key] = MartialExecutionResult.Rejected;
            }
            else if (!TryPrepare(move!, input, power, source, out plan))
                return execution.Results[key] = MartialExecutionResult.Rejected;

            var result = Execute(plan, input, style);
            if (passive != null && result is MartialExecutionResult.Completed or MartialExecutionResult.Partial)
            {
                packet = plan.Packet;
                if (passive.Cooldown > 0)
                    execution.Cooldowns[(style, passive.ID)] = _timing.CurTime + TimeSpan.FromSeconds(passive.Cooldown);
            }
            return execution.Results[key] = result;
        }
        catch
        {
            execution.Results[key] = MartialExecutionResult.Partial;
            throw;
        }
        finally
        {
            if (execution.Results.Count > MaxResults)
            {
                var oldest = execution.Results.Keys.Min(k => k.ActionId);
                execution.RetiredActionId = Math.Max(execution.RetiredActionId, oldest);
                foreach (var retired in execution.Results.Keys.Where(k => k.ActionId <= oldest).ToArray())
                    execution.Results.Remove(retired);
            }
        }
    }

    /// <summary>Отзывает статусы при удалении знания, сохраняя журнал завершённых исполнений.</summary>
    public void ClearStatuses(EntityUid user)
    {
        if (TryComp<MartialExecutionComponent>(user, out var execution))
            ClearStatuses(execution);
    }

    private bool TryPrepare(MartialMovePrototype move, in MartialActionContext input, float power,
        MartialSourceKey source, out ExecutionPlan plan)
    {
        plan = new() { Power = power, Source = source };
        if (!float.IsFinite(power) || !_mobs.IsAlive(input.User) || !_styles.CanUseMove(input.User, move.ID)
            || !TryComp<MartialKnowledgeComponent>(input.User, out var knowledge) || knowledge.Active is not { } active
            || input.Target is { } target && TerminatingOrDeleted(target)
            || !_evaluation.Matches(move.Conditions, input))
            return false;

        var style = active;
        if (move.StaminaCost != null)
        {
            var cost = new MartialSpendStamina
            {
                Subject = MartialSubject.User,
                Amount = move.StaminaCost,
            };
            if (!PrepareEffects([cost], input, style, plan, 1))
                return false;
        }
        return PrepareEffects(move.Effects, input, style, plan, 1) && !plan.Budget.Exceeded;
    }

    private MartialExecutionResult Execute(ExecutionPlan plan, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style)
    {
        var partial = false;
        foreach (var operation in plan.Operations)
        {
            // События урона, рук и статусов могут удалить участников или отозвать знание.
            if (TerminatingOrDeleted(input.User) || !_mobs.IsAlive(input.User)
                || input.Target is { } target && TerminatingOrDeleted(target)
                || !CanUse(input.User, plan.Source)
                || !TryComp<MartialKnowledgeComponent>(input.User, out var knowledge) || knowledge.Active != style)
                return MartialExecutionResult.Partial;

            if (operation.Apply == null)
            {
                ShowFeedback(operation, input);
                continue;
            }

            if (!TerminatingOrDeleted(operation.Subject) && operation.Apply(operation, input, style))
                continue;

            partial = true;
            if (operation.Effect.Required)
                break;
        }
        return partial ? MartialExecutionResult.Partial : MartialExecutionResult.Completed;
    }

    private bool CanUse(EntityUid user, MartialSourceKey source)
        => source.Kind == MartialAbilityKind.Move
            ? _styles.CanUseMove(user, source.Ability)
            : _styles.CanUsePassive(user, source.Ability)
                && _styles.Catalog.Passives[source.Ability].Mode == MartialPassiveMode.Reactive;

    private void ClearStatuses(MartialExecutionComponent execution, EntityUid? keepAllowed = null)
    {
        foreach (var status in execution.Statuses.ToArray())
        {
            if (keepAllowed is { } user && TryComp<MartialStatusSourceComponent>(status, out var source)
                && TryComp<MartialKnowledgeComponent>(user, out var knowledge) && knowledge.Active == source.Style
                && CanUse(user, source.Ability))
                continue;
            if (!TerminatingOrDeleted(status))
                QueueDel(status);
            execution.Statuses.Remove(status);
        }
    }

}
