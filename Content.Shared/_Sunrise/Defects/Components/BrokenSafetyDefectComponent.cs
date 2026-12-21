using Content.Shared.Defects.Components;

namespace Content.Shared.Defects.Components;

/// <summary>
/// После выстрела может случайно переключить режим стрельбы оружия.
/// </summary>
[RegisterComponent]
public sealed partial class BrokenSafetyDefectComponent : DefectComponent
{
    public BrokenSafetyDefectComponent()
    {
        Prob = 0.25f;
        DefectLabel = "defect-label-broken-safety";
    }

    /// <summary>
    /// Вероятность смены режима после успешного выстрела.
    /// </summary>
    [DataField]
    public float ModeChangeChance = 0.12f;
}
