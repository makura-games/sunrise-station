using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.NodeContainer;
using Content.Shared.NodeContainer.NodeGroups;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.NodeGroups;

public abstract partial class BaseNetConnectorNodeGroup<TNetType>
{
    protected virtual void LoadNodeConnectors(Node node)
    {
        foreach (var comp in EntMan.GetComponents<IBaseNetConnectorComponent<TNetType>>(node.Owner))
        {
            TrySetNetConnector(node, comp);
        }
    }

    protected void TrySetNetConnector(Node node, IBaseNetConnectorComponent<TNetType> comp)
    {
        if ((comp.NodeId == null ||
             comp.NodeId == node.Name) &&
            (NodeGroupID) comp.Voltage == node.NodeGroupID)
        {
            SetNetConnectorNet(comp);
        }
    }
}
