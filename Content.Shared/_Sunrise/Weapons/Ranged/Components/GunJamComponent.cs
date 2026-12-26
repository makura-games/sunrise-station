using Content.Shared.Defects.Components;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared.Weapons.Ranged.Components;

// Даёт оружию шанс заклинить после выстрела. Клин устраняется действием оружия
// (Z / Use In Hand) или отдельной клавишей затвора (C / CockGun).
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GunJamDefectComponent : DefectComponent
{
    public GunJamDefectComponent()
    {
        DefectLabel = "defect-label-damaged-bolt";
    }

    // Whether the gun is currently jammed.
    [DataField, AutoNetworkedField]
    public bool IsJammed;

    // Per-shot probability (0-1) of jamming after a successful shot.
    [DataField]
    public float JamChance = 0.05f;

    /// <summary>
    /// Время, необходимое персонажу для устранения клина.
    /// </summary>
    [DataField]
    public TimeSpan ClearJamDelay = TimeSpan.FromSeconds(0.600);

    // Sound to play when the gun jams (simulates the action locking up).
    [DataField]
    public SoundSpecifier SoundJamRack = new SoundPathSpecifier("/Audio/Weapons/Guns/Cock/smg_cock.ogg");

    // Minimum time between "gun is jammed" popup messages to prevent spam.
    [DataField]
    public TimeSpan PopupCooldown = TimeSpan.FromSeconds(1.0);

    // Runtime only ? not networked. Tracks when the next popup is allowed.
    public TimeSpan NextPopupTime;
}
