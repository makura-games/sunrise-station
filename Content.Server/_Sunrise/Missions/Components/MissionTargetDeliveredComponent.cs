namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Цель миссии, которую нужно доставить на станцию. Моб засчитывается, только если он не мёртв.
/// </summary>
[RegisterComponent]
public sealed partial class MissionTargetDeliveredComponent : Component;
