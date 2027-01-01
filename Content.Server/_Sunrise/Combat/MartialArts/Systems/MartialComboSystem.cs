using System.Linq;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.CombatMode;
using Content.Shared.EntityConditions;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialComboSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MartialKnowledgeComponent, MartialInputEvent>(OnInput);
        SubscribeLocalEvent<MartialRuntimeComponent, MartialKnowledgeChangedEvent>(OnChanged);
        SubscribeLocalEvent<MartialRuntimeComponent, CombatModeChangedEvent>(OnCombat);
        SubscribeLocalEvent<MartialRuntimeComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MartialRuntimeComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<MartialKnowledgeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReload, after: [typeof(SharedMartialPrototypeSystem)]);
    }

    private void OnInput(Entity<MartialKnowledgeComponent> ent, ref MartialInputEvent args)
    {
        if (args.Context.User == ent.Owner && ent.Comp.Active is { } style
            && _styles.TryGetArt(style, out var art) && art.Moves.Length > 0 && _mobs.IsAlive(ent.Owner))
        {
            var runtime = EnsureComp<MartialRuntimeComponent>(ent.Owner);
            if (!runtime.Executing)
                TryMatch(ent.Owner, runtime, art, args.Context);
        }
    }

    private void OnChanged(Entity<MartialRuntimeComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        if (args.Active == null && args.Previous is { } previous && !_mobs.IsAlive(ent.Owner)
            && _styles.TryGetArt(previous, out _))
        {
            ent.Comp.SuspendedStyle = previous;
            if (_mobs.IsDead(ent.Owner))
                ResetOnDeath(ent.Comp, previous);
            return;
        }

        if (args.Active != null && args.Active == ent.Comp.SuspendedStyle)
        {
            ent.Comp.SuspendedStyle = null;
            return;
        }
        Reset(ent.Comp);
    }

    private void OnShutdown(Entity<MartialKnowledgeComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<MartialRuntimeComponent>(ent.Owner, out var runtime))
            Reset(runtime);
    }

    private void OnCombat(Entity<MartialRuntimeComponent> ent, ref CombatModeChangedEvent args)
    {
        if (!args.IsInCombatMode && TryComp<MartialKnowledgeComponent>(ent.Owner, out var knowledge)
            && knowledge.Active is { } style && _styles.ResolveSettings(style).ResetOn.Contains(MartialReset.LeaveCombat))
            Reset(ent.Comp);
    }

    private void OnMobStateChanged(Entity<MartialRuntimeComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        if (args.NewMobState == MobState.Dead && ent.Comp.SuspendedStyle is { } style)
            ResetOnDeath(ent.Comp, style);
    }

    private void ResetOnDeath(MartialRuntimeComponent runtime, ProtoId<MartialArtPrototype> style)
    {
        if (!_styles.TryGetArt(style, out _) || _styles.ResolveSettings(style).ResetOn.Contains(MartialReset.Death))
            Reset(runtime);
    }

    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<MartialMovePrototype>() && !args.WasModified<MartialArtPrototype>()
            && !args.WasModified<MartialRulesPrototype>())
            return;

        var query = AllEntityQuery<MartialRuntimeComponent>();
        while (query.MoveNext(out _, out var runtime))
            Reset(runtime);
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
        foreach (var (move, time) in runtime.Cooldowns)
            runtime.Cooldowns[move] = time + pause;
        foreach (var (passive, time) in runtime.PassiveCooldowns)
            runtime.PassiveCooldowns[passive] = time + pause;
    }

    private void TryMatch(EntityUid user, MartialRuntimeComponent runtime, MartialArtPrototype art,
        MartialActionContext input)
    {
        var settings = _styles.ResolveSettings(art.ID);
        if (input.Kind == MartialInput.WeaponHit && settings.ResetOn.Contains(MartialReset.WeaponHit)
            || input.Kind == MartialInput.Miss && settings.ResetOn.Contains(MartialReset.Miss))
        {
            Reset(runtime);
            return;
        }

        if (input.Kind == MartialInput.Miss && !art.Moves.Any(id =>
                _styles.Catalog.Moves[id].Sequence.Any(step => step.Kind == MartialInput.Miss)))
            return;

        var window = TimeSpan.FromSeconds(settings.ComboWindow);
        var targetChanged = AppendInput(runtime, input, window, settings.HistorySize);
        var candidates = GetCandidates(runtime, art, window);
        if (targetChanged && settings.ResetOn.Contains(MartialReset.TargetChange)
            && !candidates.Exists(c => c.Move.TargetPolicy == MartialTargetPolicy.Any && c.End - c.Start > 1))
        {
            Reset(runtime);
            runtime.History.Add(input);
            candidates = GetCandidates(runtime, art, window);
        }

        while (MartialMatcher.Best(candidates) is { } best)
        {
            if (Commit(user, runtime, best.Move, best.Start, best.End)
                || runtime.History.Count != best.End || runtime.History[^1].ActionId != input.ActionId)
                return;

            candidates.Remove(best);
        }
    }

    private static bool AppendInput(MartialRuntimeComponent runtime, MartialActionContext input,
        TimeSpan window, int historySize)
    {
        var history = runtime.History;
        if (history.Count > 0 && input.Time - history[^1].Time >= window)
            Reset(runtime);

        var targetChanged = history.Count > 0 && history[^1].Target != input.Target;
        if (history.Count >= historySize)
            history.RemoveAt(0);

        history.Add(input);
        return targetChanged;
    }

    private List<MartialMatchCandidate> GetCandidates(MartialRuntimeComponent runtime,
        MartialArtPrototype art, TimeSpan window)
    {
        var candidates = MartialMatcher.FindCandidates(art.Moves.Select(id => _styles.Catalog.Moves[id]), runtime.History, window);
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var candidate = candidates[i];
            var first = runtime.History[candidate.Start];
            if (runtime.Cooldowns.GetValueOrDefault(candidate.Move.ID) > first.Time
                || !_styles.CanUseMove(first.User, candidate.Move.ID)
                || candidate.Complete && !CanSelect(runtime, candidate.Move, candidate.Start, candidate.End))
                candidates.RemoveAt(i);
        }

        return candidates;
    }

    private bool CanSelect(MartialRuntimeComponent runtime, MartialMovePrototype move, int start, int end)
    {
        var input = runtime.History[end - 1];
        if (input.Target is { } target && (TerminatingOrDeleted(target) || !move.AllowDead && _mobs.IsDead(target)))
            return false;

        for (var i = start; i < end; i++)
        {
            var step = runtime.History[i];
            if ((move.TargetPolicy == MartialTargetPolicy.Held || step.Kind is MartialInput.Grab or MartialInput.GrabRepeat)
                && (step.Target == null || _actions.HeldTarget(input.User) != step.Target))
                return false;
        }

        return _conditions.TryConditions(input.User, move.UserConditions, input.Target)
            && _conditions.TryConditions(input.Target ?? input.User, move.Conditions, input.User);
    }

    private bool Commit(EntityUid user, MartialRuntimeComponent runtime, MartialMovePrototype move, int start, int end)
    {
        if (runtime.Executing || !TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.Active is not { } style
            || start < 0 || end <= start || end > runtime.History.Count)
            return false;

        var input = runtime.History[end - 1];
        var ev = new MartialMoveMatchedEvent(move, input);
        runtime.Executing = true;
        try
        {
            RaiseLocalEvent(user, ref ev);
            if (!ev.Succeeded || !TryComp<MartialKnowledgeComponent>(user, out knowledge) || knowledge.Active != style
                || end > runtime.History.Count || runtime.History[end - 1].ActionId != input.ActionId
                || input.Target is { } target && TerminatingOrDeleted(target))
                return false;

            if (!_effects.TryApplyEffects(input.Target ?? user, move.Effects, user: user))
                return false;
        }
        finally
        {
            runtime.Executing = false;
        }

        if (move.Cooldown > 0)
            runtime.Cooldowns[move.ID] = _timing.CurTime + TimeSpan.FromSeconds(move.Cooldown);

        // Эффекты могли сменить школу или очистить историю; откат уже выполненного приёма остаётся на теле.
        if (!TryComp<MartialKnowledgeComponent>(user, out knowledge) || knowledge.Active != style
            || end > runtime.History.Count || runtime.History[end - 1].ActionId != input.ActionId)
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

    private static void Reset(MartialRuntimeComponent runtime)
    {
        runtime.SuspendedStyle = null;
        runtime.History.Clear();
    }
}
