using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.NodeContainer;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.NodeGroups;

public abstract partial class BasePowerNet<TNetType>
{
    private EntityQuery<PowerConsumerComponent> _consumerQuery;
    private EntityQuery<PowerSupplierComponent> _supplierQuery;

    private void InitConnectorQueriesSunrise(IEntityManager entMan)
    {
        _consumerQuery = entMan.GetEntityQuery<PowerConsumerComponent>();
        _supplierQuery = entMan.GetEntityQuery<PowerSupplierComponent>();
    }

    protected override void LoadNodeConnectors(Node node)
    {
        if (_consumerQuery.TryGetComponent(node.Owner, out var consumer) &&
            consumer is IBaseNetConnectorComponent<TNetType> consumerConnector)
        {
            TrySetNetConnector(node, consumerConnector);
        }

        if (_supplierQuery.TryGetComponent(node.Owner, out var supplier) &&
            supplier is IBaseNetConnectorComponent<TNetType> supplierConnector)
        {
            TrySetNetConnector(node, supplierConnector);
        }
    }
}
