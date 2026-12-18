using Robust.Shared.GameStates;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Ranged.Upgrades.Components;

public sealed partial class UpgradeableGunComponent
{
    /// <summary>
    /// Разрешает устанавливать улучшения с совпадающими категориями.
    /// </summary>
    [DataField]
    public bool AllowDuplicateUpgrades;
}
