using Content.Shared.Defects.Components;
using Robust.Shared.GameStates;

namespace Content.Shared.Weapons.Ranged.Components;

/// <summary>
/// Случайно изменяет скорострельность оружия и связывает её с вероятностью клина.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WeakRecoilSpringDefectComponent : DefectComponent
{
    public WeakRecoilSpringDefectComponent()
    {
        Prob = 0.25f;
        DefectLabel = "defect-label-weak-recoil-spring";
    }

    /// <summary>
    /// Минимальный множитель базовой скорострельности.
    /// </summary>
    [DataField]
    public float MinFireRateMultiplier = 0.75f;

    /// <summary>
    /// Максимальный множитель базовой скорострельности.
    /// </summary>
    [DataField]
    public float MaxFireRateMultiplier = 1.5f;

    /// <summary>
    /// Минимальный шанс клина, который создаёт слабая пружина.
    /// </summary>
    [DataField]
    public float MinJamChance = 0.05f;

    /// <summary>
    /// Максимальный шанс клина при самом быстром варианте пружины.
    /// </summary>
    [DataField]
    public float MaxJamChance = 0.15f;

    /// <summary>
    /// Выбранный для конкретного экземпляра множитель скорострельности.
    /// </summary>
    [AutoNetworkedField]
    public float FireRateMultiplier = 1f;
}
