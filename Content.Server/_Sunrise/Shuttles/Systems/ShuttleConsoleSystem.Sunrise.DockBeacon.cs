#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
using Content.Server._Sunrise.Shuttles.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Robust.Shared.Map;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleConsoleSystem
{
    [Dependency] private EntityQuery<FtlDockBeaconComponent> _dockBeaconQuery = default!;

    /// <summary>
    /// Обрабатывает выбор маяка доков в консоли шаттла.
    /// </summary>
    /// <returns>Ложь, если это обычный маяк и шаттл должен сесть на его место.</returns>
    private bool TryUseDockBeacon(Entity<ShuttleConsoleComponent> console, Entity<TransformComponent> beacon)
    {
        if (!_dockBeaconQuery.HasComp(beacon))
            return false;

        // Корпус берём у станции: если пол под маяком пробит, сам маяк лежит уже на земле.
        if (_station.GetOwningStation(beacon.Owner) is { } station &&
            _station.GetLargestGrid(station) is { } hull &&
            TryGetConsoleShuttle(console, out var shuttle) &&
            CanFtlToDock(console, shuttle, beacon.Comp.MapID))
        {
            FtlToDock(console, shuttle, hull);
        }

        return true;
    }

    /// <summary>
    /// Находит шаттл, которым управляет консоль, в том числе удалённая.
    /// </summary>
    private bool TryGetConsoleShuttle(Entity<ShuttleConsoleComponent> console, out Entity<ShuttleComponent> shuttle)
    {
        shuttle = default;

        var consoleUid = GetDroneConsole(console.Owner);
        if (TryComp<DroneConsoleComponent>(consoleUid, out var drone))
            consoleUid = drone.Entity;

        if (consoleUid is not { } controls ||
            Transform(controls).GridUid is not { } shuttleUid ||
            !TryComp<ShuttleComponent>(shuttleUid, out var shuttleComp))
        {
            return false;
        }

        shuttle = (shuttleUid, shuttleComp);
        return true;
    }

    private bool CanFtlToDock(
        Entity<ShuttleConsoleComponent> console,
        Entity<ShuttleComponent> shuttle,
        MapId targetMap)
    {
        // Перелёты в пределах планеты запрещены и для обычных маяков.
        if (!shuttle.Comp.Enabled || Transform(shuttle).MapID == targetMap)
            return false;

        return _shuttle.CanFTL(shuttle, out _) && _shuttle.CanFTLTo(shuttle, targetMap, console);
    }

    private void FtlToDock(Entity<ShuttleConsoleComponent> console, Entity<ShuttleComponent> shuttle, EntityUid hull)
    {
        var tagEv = new FTLTagEvent();
        RaiseLocalEvent(shuttle, ref tagEv);

        var startEv = new ShuttleConsoleFTLTravelStartEvent(console);
        RaiseLocalEvent(ref startEv);

        _shuttle.FTLToDock(shuttle, shuttle.Comp, hull, priorityTag: tagEv.Tag);
    }
}
