using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.NodeContainer;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.NodeGroups;

public sealed partial class PowerNet
{
    private EntityQuery<BatteryChargerComponent> _chargerQuery;
    private EntityQuery<BatteryDischargerComponent> _dischargerQuery;

    private void InitPowerNetConnectorQueriesSunrise(IEntityManager entMan)
    {
        _chargerQuery = entMan.GetEntityQuery<BatteryChargerComponent>();
        _dischargerQuery = entMan.GetEntityQuery<BatteryDischargerComponent>();
    }

    protected override void LoadNodeConnectors(Node node)
    {
        base.LoadNodeConnectors(node);

        if (_chargerQuery.TryGetComponent(node.Owner, out var charger))
            TrySetNetConnector(node, charger);

        if (_dischargerQuery.TryGetComponent(node.Owner, out var discharger))
            TrySetNetConnector(node, discharger);
    }
}
