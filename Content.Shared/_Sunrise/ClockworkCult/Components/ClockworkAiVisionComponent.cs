using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Источник обзора, доступный только ИИ культа.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkAiVisionComponent : Component;
