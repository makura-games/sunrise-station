using Content.Shared.Standing;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Stunnable;

public abstract partial class SharedStunSystem
{
    /// <summary>Проверяет досрочный подъём приёмом без снятия оглушения, сна и прочих запретов движения.</summary>
    public bool CanRecoverStanding(EntityUid uid)
    {
        if (!HasComp<StandingStateComponent>(uid) || HasComp<StunnedComponent>(uid) || !Blocker.CanMove(uid)
            || IntersectingStandingColliders(uid))
            return false;

        var attempt = new StandUpAttemptEvent();
        RaiseLocalEvent(uid, ref attempt);
        return !attempt.Cancelled;
    }

    /// <summary>Снимает только падение и поднимает участника, сохраняя независимые статусы контроля.</summary>
    public bool TryRecoverStanding(EntityUid uid)
    {
        if (!CanRecoverStanding(uid))
            return false;

        CancelKnockdownDoAfter(uid);
        RemComp<KnockedDownComponent>(uid);
        return _standingState.Stand(uid);
    }
}
