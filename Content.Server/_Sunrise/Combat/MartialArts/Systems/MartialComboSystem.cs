using System.Linq;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialComboSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MartialEvaluationSystem _evaluation = default!;
    [Dependency] private MartialExecutorSystem _executor = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MartialKnowledgeComponent, MartialInputEvent>(OnInput);
        SubscribeLocalEvent<MartialRuntimeComponent, MartialKnowledgeChangedEvent>(OnChanged);
        SubscribeLocalEvent<MartialRuntimeComponent, CombatModeChangedEvent>(OnCombat);
        SubscribeLocalEvent<MartialRuntimeComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MartialRuntimeComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<MartialKnowledgeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReload);
    }

    private void OnInput(Entity<MartialKnowledgeComponent> ent, ref MartialInputEvent args)
    {
        if (args.Context.User == ent.Owner && ent.Comp.Active is { } style
            && _styles.TryGetArt(style, out var art) && art.Moves.Length > 0 && _mobs.IsAlive(ent.Owner))
            TryMatch(ent.Owner, EnsureComp<MartialRuntimeComponent>(ent.Owner), art, args.Context);
    }

    private void OnChanged(Entity<MartialRuntimeComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        ent.Comp.Counters.Clear();
        ent.Comp.PairCounters.Clear();
        Reset(ent.Owner, ent.Comp);
    }

    private void OnShutdown(Entity<MartialKnowledgeComponent> ent, ref ComponentShutdown args)
    {
        _executor.ClearStatuses(ent.Owner);
        if (TryComp<MartialRuntimeComponent>(ent.Owner, out var runtime))
        {
            runtime.Counters.Clear();
            runtime.PairCounters.Clear();
            Reset(ent.Owner, runtime);
        }
    }

    private void OnCombat(Entity<MartialRuntimeComponent> ent, ref CombatModeChangedEvent args)
    {
        if (!args.IsInCombatMode && TryComp<MartialKnowledgeComponent>(ent.Owner, out var knowledge)
            && knowledge.Active is { } style && _styles.ResolveSettings(style).ResetOn.Contains(MartialReset.LeaveCombat))
            Reset(ent.Owner, ent.Comp);
    }

    private void OnMobStateChanged(Entity<MartialRuntimeComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Reset(ent.Owner, ent.Comp);
    }

    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<MartialMovePrototype>() && !args.WasModified<MartialArtPrototype>()
            && !args.WasModified<MartialRulesPrototype>())
            return;

        var query = AllEntityQuery<MartialRuntimeComponent>();
        while (query.MoveNext(out var uid, out var runtime))
            Reset(uid, runtime);
    }

    private void OnUnpaused(Entity<MartialRuntimeComponent> ent, ref EntityUnpausedEvent args)
    {
        var runtime = ent.Comp;
        var pause = args.PausedTime;
        for (var i = 0; i < runtime.History.Count; i++)
        {
            var step = runtime.History[i];
            runtime.History[i] = step with { Time = step.Time + pause };
        }
        if (TryComp<MartialPendingComponent>(ent.Owner, out var pending))
            pending.Pending = pending.Pending with { Deadline = pending.Pending.Deadline + pause };
        foreach (var (move, time) in runtime.Cooldowns)
            runtime.Cooldowns[move] = time + pause;
        foreach (var (group, time) in runtime.GroupCooldowns)
            runtime.GroupCooldowns[group] = time + pause;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<MartialRuntimeComponent, MartialPendingComponent>();
        while (query.MoveNext(out var uid, out var runtime, out var pendingComponent))
        {
            var pending = pendingComponent.Pending;
            if (!TryComp<MartialKnowledgeComponent>(uid, out var knowledge) || knowledge.Active == null
                || !_mobs.IsAlive(uid) || !TryGetPendingInput(runtime, pending, out var input)
                || !TargetIsUsable(input.User, input.Target, requireRange: true))
            {
                Reset(uid, runtime);
                continue;
            }

            if (pending.Deadline <= _timing.CurTime)
                FinishPending(uid, runtime, pending);
        }
    }

    private void TryMatch(EntityUid user, MartialRuntimeComponent runtime, MartialArtPrototype art,
        MartialActionContext input)
    {
        var settings = _styles.ResolveSettings(art.ID);
        var history = runtime.History;
        var window = TimeSpan.FromSeconds(settings.ComboWindow);
        TryComp<MartialPendingComponent>(user, out var pendingComponent);
        var targetChanged = history.Count > 0 && history[^1].Target != input.Target;

        if (input.Kind == MartialInput.WeaponHit && settings.ResetOn.Contains(MartialReset.WeaponHit)
            || input.Kind == MartialInput.Miss && settings.ResetOn.Contains(MartialReset.Miss))
        {
            Reset(user, runtime);
            return;
        }

        if (input.Kind == MartialInput.Miss && !art.Moves.Any(id =>
                _prototypes.Index(id).Sequence.Any(step => step.Kind == MartialInput.Miss)))
            return;

        var plan = art.Moves.Select(_prototypes.Index).ToArray();

        if (pendingComponent is { } pending && pending.Pending.Deadline <= input.Time)
        {
            FinishPending(user, runtime, pending.Pending);
            TryComp<MartialPendingComponent>(user, out pendingComponent);
        }

        if (history.Count > 0 && input.Time - history[^1].Time >= window)
        {
            Reset(user, runtime);
            pendingComponent = null;
        }

        if (history.Count >= settings.HistorySize)
        {
            history.RemoveAt(0);
            if (pendingComponent is { } previousPending)
            {
                var previous = previousPending.Pending;
                previousPending.Pending = previous with { Start = previous.Start - 1, End = previous.End - 1 };
            }
        }

        history.Add(input);
        var revalidateRange = pendingComponent != null;
        var candidates = GetCandidates(runtime, plan, window, revalidateRange);
        if (targetChanged && settings.ResetOn.Contains(MartialReset.TargetChange))
        {
            if (!candidates.Exists(c => c.Move.TargetPolicy == MartialTargetPolicy.Any
                && c.UnavailableReason == null && c.End - c.Start > 1))
            {
                Reset(user, runtime);
                history.Add(input);
                pendingComponent = null;
                revalidateRange = false;
                candidates = GetCandidates(runtime, plan, window, requireRange: false);
            }
        }

        HashSet<MartialMovePrototype>? failed = null;
        if (TrySelectBest(user, runtime, candidates, window, ref failed))
            return;

        if (pendingComponent is { } currentPending && TryGetPendingInput(runtime, currentPending.Pending, out _)
            && _prototypes.TryIndex(currentPending.Pending.Move, out var waitingMove)
            && CanExtend(runtime, candidates, currentPending.Pending.Start, waitingMove, window))
        {
            currentPending.Pending = currentPending.Pending with
            {
                Deadline = Deadline(waitingMove, input, window),
            };
            return;
        }

        if (pendingComponent is not { } pendingToFinish)
            return;

        FinishPending(user, runtime, pendingToFinish.Pending);
        candidates = GetCandidates(runtime, plan, window, revalidateRange);
        TrySelectBest(user, runtime, candidates, window, ref failed);
    }

    private bool TrySelectBest(EntityUid user, MartialRuntimeComponent runtime,
        List<MartialMatchCandidate> candidates, TimeSpan window, ref HashSet<MartialMovePrototype>? failed)
    {
        while (MartialMatcher.Best(candidates) is { } best)
        {
            // После завершения ожидающего приёма история может измениться. Не бросаем кости повторно.
            if (failed?.Contains(best.Move) != true && Select(user, runtime, best, candidates, window))
                return true;

            (failed ??= new()).Add(best.Move);
            candidates.Remove(best);
        }

        return false;
    }

    private List<MartialMatchCandidate> GetCandidates(MartialRuntimeComponent runtime,
        IReadOnlyList<MartialMovePrototype> plan,
        TimeSpan window, bool requireRange)
    {
        var candidates = MartialMatcher.FindCandidates(plan, runtime.History, window);
        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            var first = runtime.History[candidate.Start].Time;
            var reason = !Available(runtime, candidate.Move, runtime.History[candidate.Start].User, first)
                ? "cooldown or knowledge"
                : candidate.Complete && !CanSelect(runtime, candidate.Move, candidate.Start, candidate.End, requireRange)
                    ? "target or conditions"
                    : null;
            candidates[i] = candidate with { UnavailableReason = reason };
        }

        return candidates;
    }

    private bool CanExtend(MartialRuntimeComponent runtime, List<MartialMatchCandidate> candidates, int start,
        MartialMovePrototype waitingMove, TimeSpan window)
    {
        foreach (var candidate in candidates)
        {
            if (candidate.Complete || candidate.Start != start
                || candidate.UnavailableReason != null
                || !MartialMatcher.CanContinue(candidate, runtime.History, window, waitingMove.WaitTime))
                continue;

            return true;
        }

        return false;
    }

    private bool Available(MartialRuntimeComponent runtime, MartialMovePrototype move, EntityUid user, TimeSpan first)
        => runtime.Cooldowns.GetValueOrDefault(move.ID) <= first
            && (move.CooldownGroup == null || runtime.GroupCooldowns.GetValueOrDefault(move.CooldownGroup) <= first)
            && _styles.CanUseMove(user, move.ID);

    private bool CanSelect(MartialRuntimeComponent runtime, MartialMovePrototype move, int start, int end,
        bool requireRange)
    {
        var input = runtime.History[end - 1];
        var allowDeadTarget = move.Conditions.Any(condition =>
            condition.Kind == MartialConditionKind.Dead && condition.EffectiveSubject == MartialSubject.Target
            && !condition.Invert && condition.Sample != MartialSample.Snapshot);
        if (!TargetIsUsable(input.User, input.Target, requireRange, allowDeadTarget))
            return false;

        for (var i = start; i < end; i++)
        {
            var step = runtime.History[i];
            if ((move.TargetPolicy == MartialTargetPolicy.Held || step.Kind is MartialInput.Grab or MartialInput.GrabRepeat)
                && (step.Target == null || _actions.HeldTarget(input.User) != step.Target))
                return false;
        }

        return _evaluation.Matches(move.Conditions, input);
    }

    private bool TargetIsUsable(EntityUid user, EntityUid? target, bool requireRange, bool allowDead = false)
    {
        if (target is not { } uid)
            return true;

        return !TerminatingOrDeleted(uid) && (allowDead || !_mobs.IsDead(uid))
            && (!requireRange || _interaction.InRangeUnobstructed(user, uid));
    }

    private static TimeSpan Deadline(MartialMovePrototype move, MartialActionContext input, TimeSpan window)
        => input.Time + MartialMatcher.WaitWindow(window, move.WaitTime);

    private bool Select(EntityUid user, MartialRuntimeComponent runtime,
        MartialMatchCandidate candidate, List<MartialMatchCandidate> candidates, TimeSpan window)
    {
        var move = candidate.Move;
        var input = runtime.History[candidate.End - 1];
        var power = 1f;
        if (move.Power != null && !_evaluation.TryCalculate(move.Power, input, out power))
            return false;

        ClearPending(user);
        if (move.MatchMode == MartialMatchMode.WaitForLonger
            && CanExtend(runtime, candidates, candidate.Start, move, window))
        {
            var pending = EnsureComp<MartialPendingComponent>(user);
            pending.Pending = new(move.ID, candidate.Start, candidate.End, Deadline(move, input, window), power);
            return true;
        }

        return Commit(user, runtime, move, candidate.Start, candidate.End, power);
    }

    private void FinishPending(EntityUid user, MartialRuntimeComponent runtime, PendingMartialMove pending)
    {
        ClearPending(user);
        if (!_prototypes.TryIndex(pending.Move, out var move) || !TryGetPendingInput(runtime, pending, out var input)
            || !_mobs.IsAlive(input.User) || !TargetIsUsable(input.User, input.Target, requireRange: true)
            || !Available(runtime, move, input.User, runtime.History[pending.Start].Time)
            || !CanSelect(runtime, move, pending.Start, pending.End, requireRange: true))
            return;

        Commit(user, runtime, move, pending.Start, pending.End, pending.Power);
    }

    private bool TryGetPendingInput(MartialRuntimeComponent runtime, PendingMartialMove pending,
        out MartialActionContext input)
    {
        if (pending.Start < 0 || pending.End <= pending.Start || pending.End > runtime.History.Count)
        {
            input = default;
            return false;
        }

        input = runtime.History[pending.End - 1];
        return true;
    }

    private bool Commit(EntityUid user, MartialRuntimeComponent runtime, MartialMovePrototype move, int start, int end,
        float power)
    {
        if (!TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.Active is not { } style
            || start < 0 || end <= start || end > runtime.History.Count)
            return false;

        var input = runtime.History[end - 1];
        var ev = new MartialMoveMatchedEvent(move, input) { Power = power };
        RaiseLocalEvent(user, ref ev);
        if (!ev.Succeeded || !TryComp<MartialKnowledgeComponent>(user, out knowledge) || knowledge.Active != style
            || start < 0 || end <= start || end > runtime.History.Count)
            return false;

        var result = _executor.TryExecute(move, input, power);
        if (result is not (MartialExecutionResult.Completed or MartialExecutionResult.Partial))
            return false;

        if (move.Cooldown > 0)
            runtime.Cooldowns[move.ID] = _timing.CurTime + TimeSpan.FromSeconds(move.Cooldown);
        if (move.CooldownGroup is { } group && (move.GroupCooldown ?? move.Cooldown) > 0)
            runtime.GroupCooldowns[group] = _timing.CurTime + TimeSpan.FromSeconds(move.GroupCooldown ?? move.Cooldown);

        // Эффекты могли сменить школу или очистить историю; откат уже выполненного приёма остаётся на теле.
        if (!TryComp<MartialKnowledgeComponent>(user, out knowledge) || knowledge.Active != style
            || end > runtime.History.Count)
            return true;

        switch (move.Consume ?? _styles.ResolveSettings(style).Consume)
        {
            case MartialConsume.All:
                runtime.History.RemoveRange(0, end);
                break;
            case MartialConsume.Matched:
                runtime.History.RemoveRange(start, end - start);
                break;
        }
        return true;
    }

    private void Reset(EntityUid user, MartialRuntimeComponent runtime)
    {
        runtime.History.Clear();
        ClearPending(user);
    }

    private void ClearPending(EntityUid user)
    {
        if (HasComp<MartialPendingComponent>(user))
            RemComp<MartialPendingComponent>(user);
    }
}
