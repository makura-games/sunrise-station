namespace Content.Server._Sunrise.ClockworkCult.Silicons;

/// <summary>
/// Реконструкция затронула пустое ядро. Законы и управление станцией
/// остаются прежними до установки живого ИИ.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkPendingAiCoreComponent : Component
{
    [DataField]
    public bool Reward;
}
