using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Находит совпавшие окончания истории и возможные продолжения серии.</summary>
internal static class MartialMatcher
{
    internal static List<MartialMatchCandidate> FindCandidates(IReadOnlyList<MartialMovePrototype> plan,
        IReadOnlyList<MartialActionContext> history, TimeSpan comboWindow)
    {
        var candidates = new List<MartialMatchCandidate>();
        if (history.Count == 0)
            return candidates;

        foreach (var move in plan)
        {
            var maximumLength = Math.Min(history.Count, move.Sequence.Length);
            for (var length = 1; length <= maximumLength; length++)
            {
                var start = history.Count - length;
                var end = history.Count;
                if (!Matches(move, history, start, end, comboWindow))
                    continue;

                candidates.Add(new(move, start, end, length == move.Sequence.Length));
            }
        }

        return candidates;
    }

    internal static MartialMatchCandidate? Best(IEnumerable<MartialMatchCandidate> candidates)
    {
        MartialMatchCandidate? best = null;
        foreach (var candidate in candidates)
        {
            if (!candidate.Complete || candidate.UnavailableReason != null
                || !Preferred(candidate.Move, best?.Move))
                continue;

            best = candidate;
        }

        return best;
    }

    internal static bool CanContinue(MartialMatchCandidate candidate, IReadOnlyList<MartialActionContext> history,
        TimeSpan comboWindow, float waitTime)
    {
        var matched = candidate.End - candidate.Start;
        if (candidate.Complete || matched <= 0 || matched >= candidate.Move.Sequence.Length || waitTime <= 0)
            return false;

        var window = WaitWindow(comboWindow, waitTime);
        var remaining = candidate.Move.MaxDuration is { } duration
            ? TimeSpan.FromSeconds(duration) - (history[candidate.End - 1].Time - history[candidate.Start].Time)
            : TimeSpan.MaxValue;
        for (var i = matched; i < candidate.Move.Sequence.Length; i++)
        {
            var step = candidate.Move.Sequence[i];
            var gap = TimeSpan.FromSeconds(step.MinGap ?? 0);
            if (gap >= window || gap > remaining
                || step.MaxGap is { } max && gap > TimeSpan.FromSeconds(max)
                || candidate.Move.MaxGap is { } limit && gap > TimeSpan.FromSeconds(limit))
                return false;

            remaining -= gap;
        }

        return true;
    }

    internal static TimeSpan WaitWindow(TimeSpan comboWindow, float waitTime)
    {
        var wait = TimeSpan.FromSeconds(waitTime);
        return wait < comboWindow ? wait : comboWindow;
    }

    internal static bool Preferred(MartialMovePrototype move, MartialMovePrototype? best)
    {
        if (best == null)
            return true;

        if (move.Priority != best.Priority)
            return move.Priority > best.Priority;

        if (move.Sequence.Length != best.Sequence.Length)
            return move.Sequence.Length > best.Sequence.Length;

        return string.CompareOrdinal(move.ID, best.ID) < 0;
    }

    internal static bool Matches(MartialMovePrototype move, IReadOnlyList<MartialActionContext> history,
        int start, int end, TimeSpan comboWindow)
    {
        if (start < 0 || end <= start || end > history.Count || end - start > move.Sequence.Length)
            return false;

        var first = history[start];
        if (move.MaxDuration is { } duration
            && history[end - 1].Time - first.Time > TimeSpan.FromSeconds(duration))
            return false;

        for (var i = start; i < end; i++)
        {
            var step = move.Sequence[i - start];
            var input = history[i];
            if (input.Kind != step.Kind || step.RequireDamage && !input.DealtDamage
                || move.TargetPolicy is MartialTargetPolicy.Same or MartialTargetPolicy.Held && input.Target != first.Target
                || move.TargetPolicy == MartialTargetPolicy.Self && input.Target != input.User
                || move.TargetPolicy == MartialTargetPolicy.Held && input.Stage == null
                || step.StageChanged is { } changed && input.StageChanged != changed
                || input.Stage < step.MinStage || input.Stage > step.MaxStage
                || input.Kind is MartialInput.Grab or MartialInput.GrabRepeat && input.Stage == null)
                return false;

            if (i == start)
                continue;

            var gap = input.Time - history[i - 1].Time;
            if (gap < TimeSpan.Zero || gap >= comboWindow
                || step.MinGap is { } min && gap < TimeSpan.FromSeconds(min)
                || step.MaxGap is { } max && gap > TimeSpan.FromSeconds(max)
                || move.MaxGap is { } limit && gap > TimeSpan.FromSeconds(limit))
                return false;
        }

        return true;
    }
}

internal readonly record struct MartialMatchCandidate(MartialMovePrototype Move, int Start, int End,
    bool Complete, string? UnavailableReason = null);
