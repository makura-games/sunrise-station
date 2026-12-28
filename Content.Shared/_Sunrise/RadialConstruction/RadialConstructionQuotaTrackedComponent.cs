namespace Content.Shared._Sunrise.RadialConstruction;

/// <summary>
/// Помечает сущность, учтённую в индексе квот радиального строительства,
/// чтобы получать события смены карты и удаления без подписки на все TransformComponent.
/// </summary>
[RegisterComponent]
public sealed partial class RadialConstructionQuotaTrackedComponent : Component;
