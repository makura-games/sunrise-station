using Content.Client.Items;
using Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;

namespace Content.Client._Sunrise.Weapons.Ranged.Underbarrel;

/// <summary>Подключает индикатор обоих стволов к панели предмета.</summary>
public sealed partial class UnderbarrelGunStatusSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.ItemStatus<UnderbarrelGunComponent>(ent => new UnderbarrelGunStatusControl(ent, _gun, _containers, EntityManager));
    }
}
