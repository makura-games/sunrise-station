using Robust.Shared.GameStates;

namespace Content.Shared.Weapons.Melee;

public sealed partial class MeleeWeaponComponent
{
    /// <summary>
    /// Доля поглощения урона бронёй, которую игнорирует удар.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float ArmorPenetration;
}
