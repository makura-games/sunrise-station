using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.NodeContainer;
using Content.Shared.NodeContainer.NodeGroups;

namespace Content.Server.Power.NodeGroups
{
    public abstract class BaseNetConnectorNodeGroup<TNetType> : BaseNodeGroup
    {
        protected IEntityManager EntMan = default!;

        public override void Initialize(Node sourceNode, IEntityManager entMan)
        {
            base.Initialize(sourceNode, entMan);
            EntMan = entMan;
        }

        public override void LoadNodes(List<Node> groupNodes)
        {
            base.LoadNodes(groupNodes);

            foreach (var node in groupNodes)
            {
                // Sunrise edit start - заменяем аллоцирующий GetComponents<IBaseNetConnectorComponent> прямыми проверками в наследниках
                LoadNodeConnectors(node);
                // Sunrise edit end
            }
        }

        // Sunrise added start - прямая загрузка коннекторов без аллокаций GetComponents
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
        // Sunrise added end

        protected abstract void SetNetConnectorNet(IBaseNetConnectorComponent<TNetType> netConnectorComponent);
    }
}
