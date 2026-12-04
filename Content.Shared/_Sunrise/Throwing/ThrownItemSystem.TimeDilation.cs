using System.Numerics;
using Content.Shared._Sunrise.Throwing;
using Content.Shared.Item;
using Robust.Shared.Physics.Components;

namespace Content.Shared.Throwing;

public sealed partial class ThrownItemSystem
{
    /// <summary>Возвращает время броска с учётом всех пройденных участков замедления.</summary>
    public static TimeSpan GetFlightTime(ThrownItemComponent thrown, TimeSpan now)
    {
        var offset = thrown.FlightTimeOffset;
        if (thrown.FlightTimeScaleChangedAt is { } changedAt && now > changedAt)
            offset += (now - changedAt) * (1d - thrown.FlightTimeScale);

        return now - offset;
    }

    /// <summary>Меняет скорость часов броска, сохраняя уже пройденную часть полёта.</summary>
    internal void SetFlightTimeScale(Entity<ThrownItemComponent> thrown, float scale)
    {
        if (thrown.Comp.FlightTimeScale == scale)
            return;

        var now = _gameTiming.CurTime;
        thrown.Comp.FlightTimeOffset = now - GetFlightTime(thrown.Comp, now);
        thrown.Comp.FlightTimeScaleChangedAt = now;
        thrown.Comp.FlightTimeScale = scale;
        Dirty(thrown.Owner, thrown.Comp);
    }

    private void TrackSlidingItem(EntityUid uid, ThrownItemComponent thrown, PhysicsComponent physics)
    {
        if (_netMan.IsServer && thrown.Landed && physics.Awake && physics.LinearVelocity != Vector2.Zero &&
            !TerminatingOrDeleted(uid) && HasComp<ItemComponent>(uid))
        {
            EnsureComp<SlidingThrownItemComponent>(uid);
        }
    }

    private bool IsThrowSlowedInFlight(ThrownItemComponent thrown) =>
        thrown.FlightTimeScale < 1f &&
        (thrown.LandTime ?? thrown.ThrownTime) > GetFlightTime(thrown, _gameTiming.CurTime);
}
