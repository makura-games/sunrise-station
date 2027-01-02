using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.NodeContainer;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.NodeGroups;

public sealed partial class ApcNet
{
    private EntityQuery<ApcComponent> _apcQuery;
    private EntityQuery<ApcPowerProviderComponent> _providerQuery;

    private void InitApcConnectorQueriesSunrise(IEntityManager entMan)
    {
        _apcQuery = entMan.GetEntityQuery<ApcComponent>();
        _providerQuery = entMan.GetEntityQuery<ApcPowerProviderComponent>();
    }

    protected override void LoadNodeConnectors(Node node)
    {
        base.LoadNodeConnectors(node);

        if (_apcQuery.TryGetComponent(node.Owner, out var apc))
            TrySetNetConnector(node, apc);

        if (_providerQuery.TryGetComponent(node.Owner, out var provider))
            TrySetNetConnector(node, provider);
    }
}
