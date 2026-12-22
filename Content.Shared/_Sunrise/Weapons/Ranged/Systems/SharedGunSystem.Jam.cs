using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>
    /// Возвращает звук ручного передёргивания затвора оружия.
    /// </summary>
    public SoundSpecifier? GetRackSound(EntityUid gun)
    {
        if (TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber))
            return chamber.RackSound;

        if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
            return ballistic.SoundRack;

        return null;
    }
}
