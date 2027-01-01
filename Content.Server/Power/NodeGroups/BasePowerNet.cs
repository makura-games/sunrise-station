using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Power.Pow3r;
using Content.Shared.NodeContainer;
using Robust.Shared.Utility;

namespace Content.Server.Power.NodeGroups;

public abstract class BasePowerNet<TNetType> : BaseNetConnectorNodeGroup<TNetType>, IBasePowerNet
    where TNetType : IBasePowerNet
{
    [ViewVariables] public readonly List<PowerConsumerComponent> Consumers = new();
    [ViewVariables] public readonly List<PowerSupplierComponent> Suppliers = new();
    public PowerNetSystem PowerNetSystem = default!;

    [ViewVariables]
    public PowerState.Network NetworkNode { get; } = new();

    // Sunrise added start - кэш EntityQuery для прямого поиска коннекторов без аллокаций
    private EntityQuery<PowerConsumerComponent> _consumerQuery;
    private EntityQuery<PowerSupplierComponent> _supplierQuery;
    // Sunrise added end

    public override void Initialize(Node sourceNode, IEntityManager entMan)
    {
        base.Initialize(sourceNode, entMan);
        PowerNetSystem = entMan.EntitySysManager.GetEntitySystem<PowerNetSystem>();
        // Sunrise added start
        _consumerQuery = entMan.GetEntityQuery<PowerConsumerComponent>();
        _supplierQuery = entMan.GetEntityQuery<PowerSupplierComponent>();
        // Sunrise added end
    }

    // Sunrise added start - прямой поиск коннекторов PowerConsumer/PowerSupplier вместо GetComponents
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
    // Sunrise added end

    public bool IsConnectedNetwork => NodeCount > 1;

    public void AddConsumer(PowerConsumerComponent consumer)
    {
        DebugTools.Assert(consumer.NetworkLoad.LinkedNetwork == default);
        consumer.NetworkLoad.LinkedNetwork = default;
        Consumers.Add(consumer);
        QueueNetworkReconnect();
    }

    public void RemoveConsumer(PowerConsumerComponent consumer)
    {
        // Linked network can be default if it was re-connected twice in one tick.
        DebugTools.Assert(consumer.NetworkLoad.LinkedNetwork == default || consumer.NetworkLoad.LinkedNetwork == NetworkNode.Id);
        consumer.NetworkLoad.LinkedNetwork = default;
        Consumers.Remove(consumer);
        QueueNetworkReconnect();
    }

    public void AddSupplier(PowerSupplierComponent supplier)
    {
        DebugTools.Assert(supplier.NetworkSupply.LinkedNetwork == default);
        supplier.NetworkSupply.LinkedNetwork = default;
        Suppliers.Add(supplier);
        QueueNetworkReconnect();
    }

    public void RemoveSupplier(PowerSupplierComponent supplier)
    {
        // Linked network can be default if it was re-connected twice in one tick.
        DebugTools.Assert(supplier.NetworkSupply.LinkedNetwork == default || supplier.NetworkSupply.LinkedNetwork == NetworkNode.Id);
        supplier.NetworkSupply.LinkedNetwork = default;
        Suppliers.Remove(supplier);
        QueueNetworkReconnect();
    }

    public abstract void QueueNetworkReconnect();
}
