namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent]
public sealed partial class ClockworkBorgUpgradeComponent : Component
{
    /// <summary>Настройки обращения борга при установке улучшения.</summary>
    [DataField]
    public ClockworkBorgPreset Preset = new();
}
