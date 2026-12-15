using Content.Shared._Sunrise.Weapons.Ranged;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Weapons.Ranged;

public sealed partial class BulletholeVisualizerSystem : EntitySystem
{
    private static readonly ResPath DefaultBulletholeRsiPath = new("/Textures/_Sunrise/Effects/bulletholes.rsi");
    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnAppearanceChange(Entity<BulletholeComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        if (!args.TryGetData<string>(BulletholeVisuals.State, out var state))
            return;

        if (!_sprite.LayerMapTryGet((ent.Owner, sprite), BulletholeVisualsLayers.Bullethole, out _, false))
            _sprite.LayerMapReserve((ent.Owner, sprite), BulletholeVisualsLayers.Bullethole);

        var valid = !string.IsNullOrWhiteSpace(state);
        _sprite.LayerSetVisible((ent.Owner, sprite), BulletholeVisualsLayers.Bullethole, valid);

        if (!valid)
            return;

        _sprite.LayerSetRsi((ent.Owner, sprite), BulletholeVisualsLayers.Bullethole, DefaultBulletholeRsiPath);
        _sprite.LayerSetRsiState((ent.Owner, sprite), BulletholeVisualsLayers.Bullethole, state);
    }
}
