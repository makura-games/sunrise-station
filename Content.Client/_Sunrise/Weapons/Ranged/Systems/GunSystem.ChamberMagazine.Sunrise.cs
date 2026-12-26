using Content.Client.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameStates;

// ReSharper disable once CheckNamespace
namespace Content.Client.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    private void InitializeSunriseChamberMagazine() =>
        SubscribeLocalEvent<ChamberMagazineAmmoProviderComponent, AfterAutoHandleStateEvent>(OnSunriseChamberMagazineState);

    private void OnSunriseChamberMagazineState(Entity<ChamberMagazineAmmoProviderComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        if (!_sprite.LayerMapTryGet((ent.Owner, sprite), GunVisualLayers.Base, out var boltLayer, false))
            return;

        if (!TryComp<AppearanceComponent>(ent.Owner, out var appearance) ||
            !Appearance.TryGetData(ent.Owner, AmmoVisuals.BoltClosed, out bool boltClosed, appearance))
            return;

        var prefix = string.IsNullOrEmpty(ent.Comp.SelectedPrefix) ? "" : $"_{ent.Comp.SelectedPrefix}";
        _sprite.LayerSetRsiState((ent.Owner, sprite), boltLayer, boltClosed ? $"base{prefix}" : $"bolt-open{prefix}");
    }
}
