using Content.Shared._Sunrise.ItemEnchant;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.ItemEnchant;

/// <summary>
/// Renders visual enchantment overlays on enchanted item sprites.
/// </summary>
public sealed partial class ItemEnchantVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private AppearanceSystem _appearance = default!;

    private static readonly ResPath DefaultItemsRsi = new("/Textures/_Sunrise/ClockworkCult/Objects/items.rsi");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActiveItemEnchantComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ActiveItemEnchantComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<ActiveItemEnchantComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(EntityUid uid, ActiveItemEnchantComponent component, ComponentStartup args)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite) && TryComp<AppearanceComponent>(uid, out var appearance))
            UpdateVisuals(uid, sprite, appearance);
    }

    private void OnAppearanceChange(EntityUid uid, ActiveItemEnchantComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        UpdateVisuals(uid, args.Sprite, args.Component);
    }

    private void OnShutdown(EntityUid uid, ActiveItemEnchantComponent component, ComponentShutdown args)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        _sprite.RemoveLayer((uid, sprite), ItemEnchantLayers.Overlay, logMissing: false);
    }

    public void UpdateVisuals(EntityUid uid, SpriteComponent sprite, AppearanceComponent appearance)
    {
        if (_appearance.TryGetData<string>(uid, ItemEnchantVisuals.OverlayState, out var overlayState, appearance)
            && !string.IsNullOrEmpty(overlayState))
        {
            _sprite.LayerMapReserve((uid, sprite), ItemEnchantLayers.Overlay);

            if (sprite.BaseRSI != null && sprite.BaseRSI.TryGetState(overlayState, out _))
            {
                _sprite.LayerSetRsi((uid, sprite), ItemEnchantLayers.Overlay, sprite.BaseRSI);
            }
            else
            {
                _sprite.LayerSetRsi((uid, sprite), ItemEnchantLayers.Overlay, DefaultItemsRsi);
            }

            _sprite.LayerSetRsiState((uid, sprite), ItemEnchantLayers.Overlay, overlayState);
            _sprite.LayerSetVisible((uid, sprite), ItemEnchantLayers.Overlay, true);
        }
        else
        {
            _sprite.RemoveLayer((uid, sprite), ItemEnchantLayers.Overlay, logMissing: false);
        }
    }
}
