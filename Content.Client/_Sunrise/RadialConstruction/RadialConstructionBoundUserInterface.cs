using Content.Client._Sunrise.UserInterface.Radial;
using Content.Client.Construction;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Client.GameObjects;
using Robust.Client.Placement;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.RadialConstruction;

public sealed partial class RadialConstructionBoundUserInterface : BoundUserInterface
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlacementManager _placement = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private RadialContainer? _menu;
    private bool _selected;
    private HashSet<ProtoId<RadialStructureRecipePrototype>> _limitReachedRecipes = new();
    private Dictionary<ProtoId<RadialStructureRecipePrototype>, string> _failureReasons = new();

    public RadialConstructionBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not RadialConstructionBoundUserInterfaceState radialState)
            return;

        _limitReachedRecipes = radialState.LimitReachedRecipes;
        _failureReasons.Clear();
        if (_player.LocalEntity is { } actor)
        {
            var actorNet = _entMan.GetNetEntity(actor);
            if (radialState.PersonalLimitReachedRecipes.TryGetValue(actorNet, out var personalLimits))
                _limitReachedRecipes = personalLimits;

            if (radialState.PersonalFailureReasons.TryGetValue(actorNet, out var personalReasons))
                _failureReasons = personalReasons;
        }
    }

    protected override void Open()
    {
        base.Open();
        _selected = false;
        _menu = new RadialContainer();
        _menu.Closed += () =>
        {
            if (_selected)
                return;

            Close();
        };

        var sprite = _entMan.System<SpriteSystem>();

        if (!_entMan.TryGetComponent<RadialBuilderMaterialComponent>(Owner, out var builder))
            return;

        var recipes = new List<RadialStructureRecipePrototype>();
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.Category == builder.Category)
                recipes.Add(recipe);
        }

        var user = _player.LocalEntity;
        if (user != null)
        {
            var ev = new RadialConstructionFilterRecipesEvent(user.Value, Owner, builder.Category, recipes);
            _entMan.EventBus.RaiseLocalEvent(user.Value, ref ev);
        }

        foreach (var recipe in recipes)
        {
            var texture = sprite.Frame0(recipe.Icon);
            var radialButton = _menu.AddButton(GetRecipeLabel(recipe), texture);
            radialButton.Controller.OnPressed += _ =>
            {
                if (_limitReachedRecipes.Contains(recipe.ID))
                {
                    if (user != null)
                    {
                        var popup = _entMan.System<SharedPopupSystem>();
                        if (_failureReasons.TryGetValue(recipe.ID, out var failureReason) &&
                            !string.IsNullOrEmpty(failureReason))
                        {
                            popup.PopupEntity(failureReason, user.Value, user.Value);
                        }
                        else if (recipe.MaxCountPerMap != null)
                        {
                            popup.PopupEntity(
                                Loc.GetString("radial-construction-limit-reached", ("limit", recipe.MaxCountPerMap.Value)),
                                user.Value,
                                user.Value);
                        }
                    }
                    return;
                }

                _selected = true;
                CreateBlueprint(recipe.ResultConstruction);
                _menu.Close();
                Close();
            };
        }

        _menu.OpenAttachedLocalPlayer();
    }

    private string GetRecipeLabel(RadialStructureRecipePrototype recipe)
    {
        var name = Loc.GetString(recipe.Name);
        if (!_proto.TryIndex<ConstructionPrototype>(recipe.ResultConstruction, out var construct) ||
            !_proto.TryIndex(construct.Graph, out var graph) ||
            !graph.Nodes.TryGetValue(construct.StartNode, out var startNode))
        {
            return name;
        }

        foreach (var edge in startNode.Edges)
        {
            foreach (var step in edge.Steps)
            {
                if (step is not MaterialConstructionGraphStep materialStep)
                    continue;

                if (!_proto.TryIndex<StackPrototype>(materialStep.MaterialPrototypeId, out var stack))
                    return name;

                var materialName = Loc.GetString(stack.Name, ("amount", materialStep.Amount));
                return $"{name}\n{materialStep.Amount} {materialName}";
            }
        }

        return name;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
            return;

        if (_menu != null)
        {
            _menu.Closed = null;
            _menu.Close();
            _menu = null;
        }
    }

    private void CreateBlueprint(string id)
    {
        if (!_proto.TryIndex<ConstructionPrototype>(id, out var construct))
            return;

        if (!construct.CanRotate)
            _placement.Direction = Direction.South;

        _placement.BeginPlacing(
            new PlacementInformation
            {
                Range = 2,
                IsTile = false,
                PlacementOption = construct.PlacementMode,
            },
            new ConstructionPlacementHijack(construct));
    }
}
