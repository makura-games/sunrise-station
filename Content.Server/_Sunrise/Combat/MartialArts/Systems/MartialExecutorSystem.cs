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
using Content.Shared.Damage.Systems;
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

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Планирует и однократно выполняет эффекты выбранного сервером приёма.</summary>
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

    private const int MaxResults = 256;

    // Вложенные события не должны запускать второе исполнение посреди незавершённого плана.
    private bool _executing;

    public override void Initialize()
    {
        base.Initialize();
        InitializeOperations();
        SubscribeLocalEvent<MartialExecutionComponent, MartialKnowledgeChangedEvent>(OnKnowledgeChanged);
        SubscribeLocalEvent<MartialExecutionComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MartialStatusSourceComponent, ComponentShutdown>(OnStatusShutdown);
        SubscribeLocalEvent<MartialStatusSourceComponent, StatusEffectRemovedEvent>(OnStatusRemoved);
    }

    private void OnKnowledgeChanged(Entity<MartialExecutionComponent> ent, ref MartialKnowledgeChangedEvent args)
        => ClearStatuses(ent.Comp);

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
        if (_executing || TerminatingOrDeleted(input.User))
            return MartialExecutionResult.Rejected;

        var execution = EnsureComp<MartialExecutionComponent>(input.User);
        var key = new MartialExecutionKey(input.ActionId, move.ID);
        if (execution.Results.TryGetValue(key, out var previous))
            return previous;
        if (input.ActionId <= execution.RetiredActionId)
            return MartialExecutionResult.Rejected;

        _executing = true;
        // Запись предшествует даже проверочным событиям, чтобы рекурсивный вызов не перебросил формулы.
        execution.Results[key] = MartialExecutionResult.InProgress;
        try
        {
            if (!TryPrepare(move, input, power, out var style, out var plan))
                return execution.Results[key] = MartialExecutionResult.Rejected;

            return execution.Results[key] = Execute(plan, input, style);
        }
        catch
        {
            execution.Results[key] = MartialExecutionResult.Partial;
            throw;
        }
        finally
        {
            _executing = false;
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
        out ProtoId<MartialArtPrototype> style, out ExecutionPlan plan)
    {
        style = default;
        plan = new() { Power = power, Move = move.ID };
        if (!float.IsFinite(power) || !_mobs.IsAlive(input.User) || !_styles.CanUseMove(input.User, move.ID)
            || !TryComp<MartialKnowledgeComponent>(input.User, out var knowledge) || knowledge.Active is not { } active
            || input.Target is { } target && TerminatingOrDeleted(target)
            || !_evaluation.Matches(move.Conditions, input))
            return false;

        style = active;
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
                || !_styles.CanUseMove(input.User, plan.Move)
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

    private void ClearStatuses(MartialExecutionComponent execution)
    {
        foreach (var status in execution.Statuses.ToArray())
        {
            if (!TerminatingOrDeleted(status))
                QueueDel(status);
        }
        execution.Statuses.Clear();
    }

}
