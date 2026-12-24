using Content.Server.Pinpointer;
using Content.Shared._Sunrise.OreVents;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.OreVents;

/// <summary>
/// Наводит <see cref="OreVentPinpointerComponent"/>. Обычный пинпоинтер выбирает цель один раз и по одному компоненту,
/// а здесь важно ещё и состояние жилы: как только её обследуют, стрелка должна уйти к следующей.
/// </summary>
public sealed partial class OreVentPinpointerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PinpointerSystem _pinpointer = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextUpdate;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateInterval;

        var query = EntityQueryEnumerator<OreVentPinpointerComponent, PinpointerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var pinpointer, out var xform))
        {
            if (!pinpointer.IsActive)
                continue;

            var vent = FindHiddenVent(xform);
            _pinpointer.SetTarget((uid, pinpointer), vent);

            if (vent != null)
                continue;

            _pinpointer.TogglePinpointer((uid, pinpointer));
            _popup.PopupEntity(Loc.GetString("sunrise-ore-vents-pinpointer-no-signal"), uid);
        }
    }

    private EntityUid? FindHiddenVent(TransformComponent xform)
    {
        var position = _transform.GetWorldPosition(xform);
        EntityUid? nearest = null;
        var nearestDistance = float.MaxValue;

        var query = EntityQueryEnumerator<OreVentComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vent, out var ventXform))
        {
            if (vent.State != OreVentState.Hidden || ventXform.MapUid != xform.MapUid)
                continue;

            var distance = (_transform.GetWorldPosition(ventXform) - position).LengthSquared();
            if (distance >= nearestDistance)
                continue;

            nearest = uid;
            nearestDistance = distance;
        }

        return nearest;
    }
}
