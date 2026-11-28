using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.RadialConstruction;

/// <summary>
/// Event raised on the user to filter or modify the list of recipes displayed in the radial construction menu.
/// </summary>
[ByRefEvent]
public record struct RadialConstructionFilterRecipesEvent(
    EntityUid User,
    EntityUid Material,
    string Category,
    List<RadialStructureRecipePrototype> Recipes);

/// <summary>
/// BUI state carrying server-verified recipes that have reached their per-map limit.
/// </summary>
[Serializable, NetSerializable]
public sealed class RadialConstructionBoundUserInterfaceState : BoundUserInterfaceState
{
    public HashSet<ProtoId<RadialStructureRecipePrototype>> LimitReachedRecipes;

    /// <summary>
    /// Списки достигнутых лимитов для отдельных пользователей интерфейса.
    /// </summary>
    public readonly Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>> PersonalLimitReachedRecipes;

    public RadialConstructionBoundUserInterfaceState(
        HashSet<ProtoId<RadialStructureRecipePrototype>> limitReachedRecipes,
        Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>? personalLimitReachedRecipes = null)
    {
        LimitReachedRecipes = limitReachedRecipes;
        PersonalLimitReachedRecipes = personalLimitReachedRecipes ??
            new Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>();
    }
}
