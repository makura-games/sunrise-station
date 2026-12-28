using Content.Server.Atmos.Piping.Components;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.NodeContainer;

namespace Content.Server._Sunrise.VentCraw;

/// <summary>Публикует только локальные соединения, разрешённые для ползания.</summary>
public sealed partial class VentCrawTubeSystem : SharedVentTubeSystem
{
    [Dependency] private EntityQuery<NodeContainerComponent> _nodes = default!;
    [Dependency] private EntityQuery<VentCrawTubeComponent> _tubeQuery = default!;

    [SubscribeLocalEvent]
    private void OnRebuilt(Entity<VentCrawTubeComponent> ent, ref NodeGroupsRebuilt args)
    {
        if (!_nodes.TryComp(ent, out var nodes))
            return;

        var manifold = HasComp<GasPipeManifoldComponent>(ent);
        var position = Transform(ent).LocalPosition.Floored();
        ushort ports = 0;
        ushort links = 0;
        foreach (var node in nodes.Nodes.Values)
        {
            if (node is not PipeNode pipe || !pipe.Connectable(EntityManager))
                continue;

            var directions = AllowedDirections(pipe);
            var shift = (int) pipe.CurrentPipeLayer * PipeDirectionHelpers.PipeDirections;
            ports |= (ushort) ((int) directions << shift);

            foreach (var neighbor in pipe.ReachableNodes)
            {
                if (neighbor is not PipeNode other || other.Owner == ent.Owner ||
                    other.CurrentPipeLayer != pipe.CurrentPipeLayer || other.NodeGroupID != pipe.NodeGroupID ||
                    !_tubeQuery.HasComp(other.Owner) || !other.Connectable(EntityManager))
                    continue;

                var offset = Transform(other.Owner).LocalPosition.Floored() - position;
                // Внутренние и нестандартные связи газовой сети не являются соседними тайлами.
                if (Math.Abs(offset.X) + Math.Abs(offset.Y) != 1)
                    continue;

                var direction = offset.AsDirection().ToPipeDirection();
                if (directions.HasDirection(direction) && AllowedDirections(other).HasDirection(direction.GetOpposite()))
                    links |= (ushort) ((int) direction << shift);
            }
        }

        if (ent.Comp.Ports == ports && ent.Comp.Links == links && ent.Comp.Manifold == manifold)
            return;

        ent.Comp.Ports = ports;
        ent.Comp.Links = links;
        ent.Comp.Manifold = manifold;
        Dirty(ent);
    }

    /// <summary>Возвращает узел, через который пассажир вошёл в текущую трубу.</summary>
    public PipeNode? GetInlet(VentCrawHolderComponent holder)
    {
        return GetPort(holder.CurrentTube, holder.Layer, holder.Inlet);
    }

    /// <inheritdoc/>
    protected override bool CanTraverse(VentCrawPort current, EntityUid target, AtmosPipeLayer layer,
        PipeDirection direction)
    {
        var source = GetPort(current.Tube, layer, direction);
        var destination = GetPort(target, layer, direction.GetOpposite());
        if (source == null || destination == null || !source.ReachableNodes.Contains(destination))
            return false;

        if (!current.Tube.Comp.Manifold)
            return layer == current.Layer;

        var inlet = GetPort(current.Tube, current.Layer, current.Inlet);
        return inlet != null && (source == inlet || inlet.ReachableNodes.Contains(source));
    }

    private PipeNode? GetPort(EntityUid uid, AtmosPipeLayer layer, PipeDirection direction)
    {
        if (!_nodes.TryComp(uid, out var nodes))
            return null;

        foreach (var node in nodes.Nodes.Values)
        {
            if (node is PipeNode pipe && pipe.CurrentPipeLayer == layer &&
                AllowedDirections(pipe).HasDirection(direction) && pipe.Connectable(EntityManager))
                return pipe;
        }

        return null;
    }

    private PipeDirection AllowedDirections(PipeNode pipe)
    {
        if (TryComp<GasPipeManifoldComponent>(pipe.Owner, out var manifold) &&
            !manifold.InletNames.Contains(pipe.Name) && !manifold.OutletNames.Contains(pipe.Name))
            return PipeDirection.None;

        // У двухпортовой решётки для ползания открыт только основной патрубок.
        if (HasComp<VentCrawEntryComponent>(pipe.Owner))
            return pipe.CurrentPipeDirection & PipeDirection.South.RotatePipeDirection(Transform(pipe.Owner).LocalRotation);

        return pipe.CurrentPipeDirection;
    }
}
