using Content.Client.Items.UI;
using Content.Client.Message;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Weapons.Ranged.Underbarrel;

/// <summary>Показывает режим и боезапас основного и дополнительного стволов.</summary>
public sealed class UnderbarrelGunStatusControl : PollingItemStatusControl<UnderbarrelGunStatusControl.Data>
{
    private readonly Entity<UnderbarrelGunComponent> _rifle;
    private readonly SharedGunSystem _gun;
    private readonly SharedContainerSystem _containers;
    private readonly IEntityManager _entities;
    private readonly RichTextLabel _label;

    public UnderbarrelGunStatusControl(Entity<UnderbarrelGunComponent> rifle, SharedGunSystem gun, SharedContainerSystem containers, IEntityManager entities)
    {
        _rifle = rifle;
        _gun = gun;
        _containers = containers;
        _entities = entities;
        _label = new RichTextLabel { StyleClasses = { StyleClass.ItemStatus } };
        AddChild(_label);
    }

    protected override Data PollData()
    {
        var launcher = _rifle.Comp.LauncherEntity;
        var launcherExists = launcher is { } uid && _entities.EntityExists(uid);
        var grenadeCount = launcherExists ? _gun.GetAmmoCount(launcher!.Value) : 0;
        if (launcherExists && _containers.TryGetContainer(launcher!.Value, "ballistic-ammo", out var ammo) &&
            ammo.ContainedEntities.Count > 0 &&
            _entities.TryGetComponent<CartridgeAmmoComponent>(ammo.ContainedEntities[^1], out var cartridge) && cartridge.Spent)
        {
            grenadeCount = Math.Max(0, grenadeCount - 1);
        }
        return new Data(_rifle.Comp.Active, _rifle.Comp.BreechOpen, _gun.GetAmmoCount(_rifle), _gun.GetAmmoCapacity(_rifle),
            grenadeCount,
            launcherExists ? _gun.GetAmmoCapacity(launcher!.Value) : 0);
    }

    protected override void Update(in Data data)
    {
        _label.SetMarkup(Loc.GetString("underbarrel-status",
            ("mode", Loc.GetString(data.Active ? "underbarrel-mode-launcher" : "underbarrel-mode-primary")),
            ("breech", Loc.GetString(data.BreechOpen ? "underbarrel-breech-state-open" : "underbarrel-breech-state-closed")),
            ("primary", data.Primary), ("primaryMax", data.PrimaryMax),
            ("grenades", data.Grenades), ("grenadesMax", data.GrenadesMax)));
    }

    public readonly record struct Data(bool Active, bool BreechOpen, int Primary, int PrimaryMax, int Grenades, int GrenadesMax);
}
