using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Map;
using Robust.Shared.Localization;

namespace Content.Shared._Sunrise.RadialConstruction;

/// <summary>
/// Дополнительная политика строительства по месту, в том числе при завершении резервации.
/// </summary>
[ByRefEvent]
public record struct RadialConstructionAttemptEvent(
    EntityUid User,
    string ConstructionId,
    EntityCoordinates Location,
    RadialConstructionSystem.ConstructionReservation? Reservation = null,
    bool Cancelled = false,
    RadialStructureRecipePrototype? Recipe = null,
    LocId? Failure = null,
    (string, object)[]? FailureArgs = null);

/// <summary>
/// Событие на пользователе для фильтрации и изменения рецептов радиального меню строительства.
/// </summary>
[ByRefEvent]
public record struct RadialConstructionFilterRecipesEvent(
    EntityUid User,
    EntityUid Material,
    string Category,
    List<RadialStructureRecipePrototype> Recipes);

/// <summary>
/// Состояние BUI с проверенными сервером рецептами, достигшими лимита карты.
/// </summary>
[Serializable, NetSerializable]
public sealed class RadialConstructionBoundUserInterfaceState : BoundUserInterfaceState
{
    public HashSet<ProtoId<RadialStructureRecipePrototype>> LimitReachedRecipes;

    /// <summary>
    /// Списки достигнутых лимитов для отдельных пользователей интерфейса.
    /// </summary>
    public readonly Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>> PersonalLimitReachedRecipes;

    /// <summary>
    /// Причины блокировки рецептов для отдельных пользователей интерфейса.
    /// </summary>
    public readonly Dictionary<NetEntity, Dictionary<ProtoId<RadialStructureRecipePrototype>, string>> PersonalFailureReasons;

    public RadialConstructionBoundUserInterfaceState(
        HashSet<ProtoId<RadialStructureRecipePrototype>> limitReachedRecipes,
        Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>? personalLimitReachedRecipes = null,
        Dictionary<NetEntity, Dictionary<ProtoId<RadialStructureRecipePrototype>, string>>? personalFailureReasons = null)
    {
        LimitReachedRecipes = limitReachedRecipes;
        PersonalLimitReachedRecipes = personalLimitReachedRecipes ??
            new Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>();
        PersonalFailureReasons = personalFailureReasons ??
            new Dictionary<NetEntity, Dictionary<ProtoId<RadialStructureRecipePrototype>, string>>();
    }
}
