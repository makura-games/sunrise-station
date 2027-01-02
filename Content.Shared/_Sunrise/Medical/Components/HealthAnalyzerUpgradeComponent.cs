using Robust.Shared.Audio;

namespace Content.Server._Sunrise.Medical.Components;

/// <summary>
/// Компонент одноразового модуля улучшения, наделяющего анализатор здоровья или картридж MedTek
/// функцией химического анализа посторонних веществ в кровотоке.
/// </summary>
[RegisterComponent]
public sealed partial class HealthAnalyzerUpgradeComponent : Component
{
    /// <summary>
    /// Звук, проигрываемый при успешной установке модуля улучшения.
    /// </summary>
    [DataField]
    public SoundSpecifier? UpgradeSound = new SoundPathSpecifier("/Audio/Machines/beep.ogg");
}
