using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.RadialConstruction;

public sealed partial class RadialConstructionSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadialBuilderMaterialComponent, UseInHandEvent>(OnUseInHand);
    }

    private void OnUseInHand(Entity<RadialBuilderMaterialComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!CanOpenMenu(ent, args.User))
            return;

        _ui.TryToggleUi(ent.Owner, RadialConstructionUiKey.Key, args.User);
        args.Handled = true;
    }

    public bool CanOpenMenu(Entity<RadialBuilderMaterialComponent> ent, EntityUid user)
    {
        if (ent.Comp.Whitelist == null)
            return true;

        return _whitelist.IsValid(ent.Comp.Whitelist, user);
    }

    public bool CanConstruct(EntityUid user, RadialStructureRecipePrototype recipe, bool quiet = false)
    {
        if (recipe.MaxCountPerMap == null)
            return true;

        if (!_xformQuery.TryGetComponent(user, out var userXform))
            return true;

        var mapId = userXform.MapID;
        var targetProtoId = recipe.ResultPrototype?.Id;

        if (targetProtoId == null && _proto.TryIndex(recipe.ResultConstruction, out var construction))
        {
            if (_proto.TryIndex(construction.Graph, out var graph)
                && graph.Nodes.TryGetValue(construction.TargetNode, out var node)
                && node.Entity != null)
            {
                targetProtoId = node.Entity.GetId(null, user, new Content.Shared.Construction.GraphNodeEntityArgs(EntityManager));
            }
        }

        if (targetProtoId == null)
            return true;

        var count = 0;
        var query = AllEntityQuery<TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out _, out var xform, out var meta))
        {
            if (xform.MapID != mapId)
                continue;

            if (meta.EntityPrototype?.ID == targetProtoId)
            {
                count++;
                if (count >= recipe.MaxCountPerMap.Value)
                {
                    if (!quiet)
                    {
                        _popup.PopupClient(
                            Loc.GetString("radial-construction-limit-reached", ("limit", recipe.MaxCountPerMap.Value)),
                            user,
                            user);
                    }
                    return false;
                }
            }
        }

        return true;
    }
}
