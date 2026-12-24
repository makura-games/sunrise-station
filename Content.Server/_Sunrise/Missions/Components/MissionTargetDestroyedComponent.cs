namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Цель миссии, которую нужно уничтожить: постройка или гнездо должны исчезнуть, моб - погибнуть, страж - проиграть бой.
/// </summary>
[RegisterComponent]
public sealed partial class MissionTargetDestroyedComponent : Component;
