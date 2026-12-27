using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Pirate;

namespace Content.Server._Sunrise.StationEvents.Systems;

/// <summary>
/// Определяет станции и сущности пиратской бухты, исключённые из станционных событий.
/// </summary>
public sealed partial class PirateStationEventProtectionSystem : EntitySystem
{
    [Dependency] private StationSystem _station = default!;

    /// <summary>
    /// Проверяет принадлежность к пиратской станции или гриду бухты до регистрации станции.
    /// </summary>
    public bool IsProtected(EntityUid? uid)
    {
        if (uid == null)
            return false;

        if (HasComp<PirateStationComponent>(uid) || HasComp<PirateBaseComponent>(uid))
            return true;

        if (!TryComp<TransformComponent>(uid, out var xform))
            return false;

        return HasComp<PirateBaseComponent>(xform.GridUid) ||
               HasComp<PirateStationComponent>(_station.GetOwningStation(uid.Value, xform));
    }
}
