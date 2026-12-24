using Content.Server._Sunrise.Planets;
using Content.Shared.Store;

namespace Content.Server._Sunrise.Store.Conditions;

/// <summary>
/// Товар есть только в магазине, который стоит на планете или на станции, что на ней построена.
/// </summary>
public sealed partial class StoreOnPlanetCondition : ListingCondition
{
    public override bool Condition(ListingConditionArgs args)
    {
        return args.StoreEntity is { } store && args.EntityManager.System<PlanetSystem>().TryGetPlanet(store, out _);
    }
}
