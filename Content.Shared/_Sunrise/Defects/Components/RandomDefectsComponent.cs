using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;

namespace Content.Shared.Defects.Components;

// Marker component that causes DefectSystem to roll each
// DefectComponent.Prob at MapInit, removing defects that fail.
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RandomDefectsComponent : Component
{
    /// <summary>
    /// Множитель вероятности выпадения каждого дефекта.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DefectChanceMultiplier = 1f;

    /// <summary>
    /// Множитель силы последствий активных дефектов.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DefectSeverityMultiplier = 1f;

    /// <summary>
    /// Определяет, нужно ли добавлять информацию о дефектах в имя и описание сущности.
    /// </summary>
    [DataField]
    public bool UpdateEntityMetadata = true;
}
