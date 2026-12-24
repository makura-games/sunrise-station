namespace Content.Server._Sunrise.Medical.Components;

/// <summary>
/// Серверный компонент-маркер для картриджей MedTek, обладающих функцией химического анализа крови.
/// При установке такого картриджа в КПК активирует отображение посторонних реагентов в анализаторе здоровья.
/// </summary>
[RegisterComponent]
public sealed partial class BloodstreamCartridgeUpgradeComponent : Component
{
}
