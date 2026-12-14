using Content.Shared._Sunrise.Weapons.Ranged;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Weapons.Ranged;

public sealed class BulletholeVisualizerSystem : EntitySystem
{
    private const string DefaultBulletholeRsiPath = "/Textures/_Sunrise/Effects/bulletholes.rsi";
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AppearanceComponent, AppearanceChangeEvent>(OnAppearanceChange);
    }

    private void OnAppearanceChange(EntityUid uid, AppearanceComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        if (!AppearanceSystem.TryGetData<string>(uid, BulletholeVisuals.State, out var state, args.Component))
            return;

        if (!_sprite.LayerMapTryGet((uid, sprite), BulletholeVisualsLayers.Bullethole, out _, false))
            _sprite.LayerMapReserve((uid, sprite), BulletholeVisualsLayers.Bullethole);

        var valid = !string.IsNullOrWhiteSpace(state);
        _sprite.LayerSetVisible((uid, sprite), BulletholeVisualsLayers.Bullethole, valid);

        if (!valid)
            return;

        _sprite.LayerSetRsi((uid, sprite), BulletholeVisualsLayers.Bullethole, new ResPath(DefaultBulletholeRsiPath));
        _sprite.LayerSetRsiState((uid, sprite), BulletholeVisualsLayers.Bullethole, state);
    }
}
