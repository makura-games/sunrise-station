using Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;
using Content.Shared.Weapons.Ranged.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    // Выбор встроенного оружия и сброс очереди выстрелов при смене режима.
    private bool IsUnderbarrelSelected(EntityUid rifle)
    {
        return TryComp<UnderbarrelGunComponent>(rifle, out var underbarrel) && underbarrel.Active;
    }

    private bool TryGetUnderbarrelGun(EntityUid rifle, out Entity<GunComponent> gun)
    {
        gun = default;
        if (!TryComp<UnderbarrelGunComponent>(rifle, out var underbarrel) ||
            !underbarrel.Active || underbarrel.LauncherEntity is not { } launcher ||
            TerminatingOrDeleted(launcher) || !TryComp<GunComponent>(launcher, out var component) ||
            Transform(launcher).ParentUid != rifle)
            return false;

        gun = (launcher, component);
        return true;
    }

    /// <summary>Сбрасывает состояние стрельбы обоих стволов перед переключением.</summary>
    public void StopUnderbarrelShooting(EntityUid rifle, EntityUid launcher)
    {
        if (TryComp<GunComponent>(rifle, out var rifleGun))
            StopShooting((rifle, rifleGun));
        if (TryComp<GunComponent>(launcher, out var launcherGun))
            StopShooting((launcher, launcherGun));
    }
}
