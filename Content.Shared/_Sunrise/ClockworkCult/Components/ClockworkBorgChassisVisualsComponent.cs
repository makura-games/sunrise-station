using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Явные слои исходного шасси, заменяемые заводной оболочкой.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBorgChassisVisualsComponent : Component
{
    /// <summary>Стабильные ключи заменяемых слоёв и их индексы в исходном прототипе.</summary>
    [DataField]
    public Dictionary<string, int> ReplacedLayers = new();
}
