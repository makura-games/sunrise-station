using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

public sealed partial class ClockworkTimeStopDomeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private float _updateTimer = 0f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkTimeSlowedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;

        var slowedQuery = EntityQueryEnumerator<ClockworkTimeSlowedComponent>();
        while (slowedQuery.MoveNext(out var uid, out var slowed))
        {
            if (curTime >= slowed.ExpiresAt)
            {
                RemCompDeferred<ClockworkTimeSlowedComponent>(uid);
                _movementSpeed.RefreshMovementSpeedModifiers(uid);
            }
        }

        _updateTimer += frameTime;
        if (_updateTimer < 0.4f)
            return;
        _updateTimer = 0f;

        var domeQuery = EntityQueryEnumerator<ClockworkTimeStopDomeComponent, TransformComponent>();
        while (domeQuery.MoveNext(out _, out var dome, out var xform))
        {
            var coords = _xformQuery.GetComponent(xform.Owner).Coordinates;
            var mapCoords = xform.MapPosition;

            foreach (var ent in _lookup.GetEntitiesInRange(mapCoords, dome.Radius))
            {
                if (_cultistQuery.HasComponent(ent))
                    continue;

                var slowedComp = EnsureComp<ClockworkTimeSlowedComponent>(ent);
                slowedComp.SpeedModifier = dome.SpeedMultiplier;
                slowedComp.ExpiresAt = curTime + TimeSpan.FromSeconds(1.0);
                Dirty(ent, slowedComp);

                _movementSpeed.RefreshMovementSpeedModifiers(ent);
            }
        }
    }

    private void OnRefreshMovementSpeed(EntityUid uid, ClockworkTimeSlowedComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(comp.SpeedModifier, comp.SpeedModifier);
    }
}
