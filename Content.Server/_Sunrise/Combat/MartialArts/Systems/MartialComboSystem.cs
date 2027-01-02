using System.Linq;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Melee;
using Content.Shared.EntityConditions;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialComboSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeTechniques();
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
            if (runtime.Executing)
                return;

            var input = args.Context;
            if (art.SurpriseDelay is { } delay)
            {
                input = input with { Surprise = input.Time >= runtime.SurpriseReady };
                runtime.SurpriseReady = input.Time + TimeSpan.FromSeconds(delay);
                Reveal(ent.Owner);
            }

            // Удар режущим оружием допускает одиночный приём, но прерывает безоружную серию.
            if (input.Kind == MartialInput.WeaponHit && art.SurpriseDelay != null
                && TryComp<MeleeWeaponComponent>(input.Source, out var weapon)
                && weapon.Damage.DamageDict.TryGetValue("Slash", out var slash) && slash > 0)
            {
                Reset(runtime);
                input = input with { Kind = MartialInput.Harm, Cutting = true };
            }

            TryMatch(ent.Owner, runtime, art, input);
            if (input.Cutting)
                Reset(runtime);
            UpdateIndicator(ent.Owner, runtime);
        }
    }

    private void OnChanged(Entity<MartialRuntimeComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        ent.Comp.Repetitions = 0;
        ent.Comp.Power = 1;
        ent.Comp.SurpriseReady = TimeSpan.Zero;
        if (args.Active == null && args.Previous is { } previous && !_mobs.IsAlive(ent.Owner)
            && _styles.TryGetArt(previous, out _))
        {
            ent.Comp.SuspendedStyle = previous;
            ClearIndicator(ent.Owner);
            if (_mobs.IsDead(ent.Owner))
                ResetOnDeath(ent.Comp, previous);
            return;
        }

        if (args.Active != null && args.Active == ent.Comp.SuspendedStyle)
        {
            ent.Comp.SuspendedStyle = null;
            UpdateIndicator(ent.Owner, ent.Comp);
            return;
        }
        Reset(ent.Comp);
        ClearIndicator(ent.Owner);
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
        {
            Reset(ent.Comp);
            ClearIndicator(ent.Owner);
        }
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
        while (query.MoveNext(out var uid, out var runtime))
        {
            Reset(runtime);
            ClearIndicator(uid);
        }
    }

    private void OnUnpaused(Entity<MartialRuntimeComponent> ent, ref EntityUnpausedEvent args)
    {
        var runtime = ent.Comp;
        var pause = args.PausedTime;
        runtime.SurpriseReady += pause;
        runtime.PowerEnds += pause;
        runtime.StillSince += pause;
        runtime.LastStrike += pause;
        for (var i = 0; i < runtime.History.Count; i++)
        {
            var step = runtime.History[i];
            runtime.History[i] = step with { Time = step.Time + pause };
        }
        foreach (var (move, time) in runtime.Cooldowns)
            runtime.Cooldowns[move] = time + pause;
        foreach (var (passive, time) in runtime.PassiveCooldowns)
            runtime.PassiveCooldowns[passive] = time + pause;
        UpdateIndicator(ent.Owner, runtime);
    }

    private void TryMatch(EntityUid user, MartialRuntimeComponent runtime, MartialArtPrototype art,
        MartialActionContext input)
    {
        var settings = _styles.ResolveSettings(art.ID);
        if (art.SeriesCooldown > 0 && runtime.Cooldowns.GetValueOrDefault(art.Moves[0]) > input.Time
            || art.Ability == MartialAbility.MimeChucks && (input.Wide || input.Source != user)
            || input.Kind == MartialInput.Harm && input.Source != user && art.GloveFamily is { } family
                && (!TryPrototype(input.Source, out var source) ||
                    !_prototypes.EnumerateAllParents<EntityPrototype>(source.ID, true).Any(p => p.id == family))
            || input.Kind == MartialInput.WeaponHit && settings.ResetOn.Contains(MartialReset.WeaponHit)
            || input.Kind == MartialInput.Miss && settings.ResetOn.Contains(MartialReset.Miss))
        {
            Reset(runtime);
            return;
        }

        if (input.Kind == MartialInput.Miss && !art.Moves.Any(id =>
                _styles.Catalog.Moves[id].Sequence.Any(step => step.Kind == MartialInput.Miss)))
            return;

        var window = TimeSpan.FromSeconds(settings.ComboWindow);
        if (input.Kind == MartialInput.Harm)
        {
            if (input.Time - runtime.LastStrike >= window || runtime.History.Count > 0 && runtime.History[^1].Target != input.Target)
                runtime.Repetitions = 0;
            runtime.LastStrike = input.Time;
        }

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
        if (input.Cutting && move.Surprise == null
            || move.UserDown is { } down && input.UserState.Down != down
            || move.TargetDown is { } prone && input.TargetState?.Down != prone
            || input.UserState.Speed < move.MinSpeed
            || move.Surprise is { } ready && input.Surprise != ready
            || move.RequireExhaustedHold && (input.Stage != SunriseGrabStage.Suffocate
                || input.TargetState is not { Alive: true, Exhausted: true } || _actions.HeldTarget(input.User) != input.Target))
            return false;

        if (input.Target is { } target && (TerminatingOrDeleted(target) || !move.AllowDead && _mobs.IsDead(target)))
            return false;

        for (var i = start; i < end; i++)
        {
            var step = runtime.History[i];
            if (move.TargetPolicy != MartialTargetPolicy.Held && step.Kind is not (MartialInput.Grab or MartialInput.GrabRepeat))
                continue;

            if (step.Target == null || _actions.HeldTarget(input.User) != step.Target
                && (move.TargetPolicy == MartialTargetPolicy.Held
                    || !move.Effects.Any(effect => effect is MartialReleaseGrab { AnyHolder: true })))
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
        runtime.SurpriseOpener = runtime.History[start].Surprise;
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
            runtime.SurpriseOpener = false;
        }

        var art = _styles.Catalog.Arts[style];
        if (art.SeriesCooldown > 0)
        {
            var until = _timing.CurTime + TimeSpan.FromSeconds(art.SeriesCooldown);
            foreach (var id in art.Moves)
                runtime.Cooldowns[id] = until;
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

    private void UpdateIndicator(EntityUid user, MartialRuntimeComponent runtime)
    {
        if (!TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.Active is not { } style)
            return;

        if (runtime.History.Count == 0 || !_styles.TryGetArt(style, out var art))
        {
            ClearIndicator(user);
            return;
        }

        var window = TimeSpan.FromSeconds(_styles.ResolveSettings(style).ComboWindow);
        var steps = 0;
        // Для шкалы достаточно незавершённых серий. Условия эффектов повторно не проверяем.
        var history = runtime.History;
        foreach (var id in art.Moves)
        {
            var move = _styles.Catalog.Moves[id];
            if (move.Sequence.Length <= steps + 1 || !_styles.CanUseMove(user, id))
                continue;

            for (var length = Math.Min(history.Count, move.Sequence.Length - 1); length > steps; length--)
            {
                var start = history.Count - length;
                if (runtime.Cooldowns.GetValueOrDefault(id) > history[start].Time
                    || !MartialMatcher.Matches(move, history, start, history.Count, window))
                    continue;

                steps = length;
                break;
            }
        }

        if (steps == 0)
        {
            ClearIndicator(user);
            return;
        }

        knowledge.ComboSteps = steps;
        knowledge.ComboEnds = runtime.History[^1].Time + window;
        Dirty(user, knowledge);
    }

    private void ClearIndicator(EntityUid user)
    {
        if (!TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.ComboSteps == 0)
            return;

        knowledge.ComboSteps = 0;
        knowledge.ComboEnds = TimeSpan.Zero;
        Dirty(user, knowledge);
    }

    private static void Reset(MartialRuntimeComponent runtime)
    {
        runtime.SuspendedStyle = null;
        runtime.History.Clear();
    }
}
