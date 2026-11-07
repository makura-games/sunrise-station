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
