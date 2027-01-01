using System.Numerics;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.Map.Components;

namespace Content.Shared._Sunrise.VentCraw;

/// <summary>Труба и входной порт, от которых зависит выбор следующего сегмента.</summary>
public readonly record struct VentCrawPort(Entity<VentCrawTubeComponent> Tube, AtmosPipeLayer Layer, PipeDirection Inlet);

/// <summary>Выбор соседней трубы по доступным в пределах видимости портам.</summary>
public abstract partial class SharedVentTubeSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityQuery<VentCrawTubeComponent> _tubes = default!;

    /// <summary>Извлекает четыре направления одного слоя из общей маски.</summary>
    public static PipeDirection Directions(ushort mask, AtmosPipeLayer layer)
    {
        return (PipeDirection) (mask >> ((int) layer * PipeDirectionHelpers.PipeDirections)) & PipeDirection.Fourway;
    }

    /// <summary>После запроса поворота приоритет имеет зажатое поперечное направление.</summary>
    public static PipeDirection SelectDirection(PipeDirection links, PipeDirection forward, PipeDirection held, PipeDirection turn)
    {
        if (BitOperations.IsPow2((uint) turn) && (links & turn) != 0)
            return turn;

        var available = links & held;
        if (forward != PipeDirection.None)
        {
            var side = available & ~(forward | forward.GetOpposite());
            if (side != PipeDirection.None)
                available = side;
            else if ((available & forward) != 0)
                return forward;
        }

        // При неоднозначном вводе ждём явного выбора, не ищем диагональную трубу.
        return BitOperations.IsPow2((uint) available) ? available : PipeDirection.None;
    }

    /// <summary>Проверяет существование входного порта в последней достигнутой трубе.</summary>
    public bool TryGetCurrent(VentCrawHolderComponent holder, out VentCrawPort current)
    {
        var uid = holder.CurrentTube;
        current = default;
        if (!_tubes.TryComp(uid, out var tube) || !Transform(uid).Anchored ||
            (Directions(tube.Ports, holder.Layer) & holder.Inlet) == 0)
            return false;

        current = new VentCrawPort((uid, tube), holder.Layer, holder.Inlet);
        return true;
    }

    /// <summary>Определяет направление по известным соединениям до поиска сущности в PVS.</summary>
    public static PipeDirection GetLinks(VentCrawPort current)
    {
        var links = Directions(current.Tube.Comp.Links, current.Layer);
        if (current.Tube.Comp.Manifold)
        {
            // Обратно можно идти только через исходный порт.
            var opposite = current.Inlet.GetOpposite();
            for (var layer = AtmosPipeLayer.Primary; layer <= AtmosPipeLayer.Tertiary; layer++)
                links |= Directions(current.Tube.Comp.Links, layer) & opposite;
        }

        return links;
    }

    /// <summary>Предпочитает текущий слой. Если нужного соседа нет в PVS, ждёт его появления.</summary>
    public bool TryGetNext(VentCrawPort current, PipeDirection direction, out VentCrawPort next)
    {
        next = default;
        var layer = current.Layer;
        if ((Directions(current.Tube.Comp.Links, layer) & direction) == 0)
        {
            if (!current.Tube.Comp.Manifold || direction != current.Inlet.GetOpposite())
                return false;

            for (layer = AtmosPipeLayer.Primary; layer <= AtmosPipeLayer.Tertiary; layer++)
            {
                if ((Directions(current.Tube.Comp.Links, layer) & direction) != 0)
                    break;
            }

            if (layer > AtmosPipeLayer.Tertiary)
                return false;
        }

        var xform = Transform(current.Tube);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var mapGrid))
            return false;

        var opposite = direction.GetOpposite();
        foreach (var uid in _map.GetInDir(grid, mapGrid, xform.Coordinates, direction.ToDirection()))
        {
            if (!_tubes.TryComp(uid, out var tube) || (Directions(tube.Links, layer) & opposite) == 0 ||
                !CanTraverse(current, uid, layer, direction))
                continue;

            next = new VentCrawPort((uid, tube), layer, opposite);
            return true;
        }

        return false;
    }

    /// <summary>Сервер дополнительно сверяет переход с актуальными узлами атмоса.</summary>
    protected virtual bool CanTraverse(VentCrawPort current, EntityUid target, AtmosPipeLayer layer,
        PipeDirection direction) => true;
}
