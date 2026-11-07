using System.Linq;
using Content.Shared._Sunrise.Disguise;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Disguise;

public sealed partial class DisguiseVisualizerSystem : VisualizerSystem<DisguisableComponent>
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    protected override void OnAppearanceChange(EntityUid uid, DisguisableComponent component, ref AppearanceChangeEvent args)
    {
        base.OnAppearanceChange(uid, component, ref args);

        var sprite = args.Sprite;
        if (sprite == null)
            return;

        if (!AppearanceSystem.TryGetData<bool>(uid, DisguiseVisuals.Disguised, out var disguised, args.Component))
            disguised = false;

        if (disguised && AppearanceSystem.TryGetData<string>(uid, DisguiseVisuals.PrototypeId, out var protoId, args.Component))
        {
            ApplyDisguise(uid, sprite, protoId);
        }
        else
        {
            RemoveDisguise(uid, sprite);
        }
    }

    private void ApplyDisguise(EntityUid uid, SpriteComponent sprite, string protoId)
    {
        if (!_proto.TryIndex<EntityPrototype>(protoId, out var targetProto))
            return;

        if (!targetProto.TryComp(out SpriteComponent? protoSprite, _factory))
            return;

        if (!SpriteSystem.LayerMapTryGet((uid, sprite), DisguiseVisualLayers.Disguise, out var disguiseLayerIndex, false))
        {
            disguiseLayerIndex = SpriteSystem.LayerMapReserve((uid, sprite), DisguiseVisualLayers.Disguise);
        }

        for (var i = 0; i < sprite.AllLayers.Count(); i++)
        {
            if (i != disguiseLayerIndex)
                SpriteSystem.LayerSetVisible((uid, sprite), i, false);
        }

        var protoLayer = protoSprite.AllLayers.FirstOrDefault();
        if (protoLayer?.Rsi != null)
        {
            SpriteSystem.LayerSetRsi((uid, sprite), disguiseLayerIndex, protoLayer.Rsi);
            SpriteSystem.LayerSetRsiState((uid, sprite), disguiseLayerIndex, protoLayer.RsiState);
        }
        else if (protoSprite.BaseRSI != null)
        {
            SpriteSystem.LayerSetRsi((uid, sprite), disguiseLayerIndex, protoSprite.BaseRSI);
            if (protoLayer != null)
                SpriteSystem.LayerSetRsiState((uid, sprite), disguiseLayerIndex, protoLayer.RsiState);
        }

        SpriteSystem.LayerSetVisible((uid, sprite), disguiseLayerIndex, true);
    }

    private void RemoveDisguise(EntityUid uid, SpriteComponent sprite)
    {
        int? disguiseLayerIndex = null;
        if (SpriteSystem.LayerMapTryGet((uid, sprite), DisguiseVisualLayers.Disguise, out var foundIndex, false))
        {
            disguiseLayerIndex = foundIndex;
            SpriteSystem.LayerSetVisible((uid, sprite), foundIndex, false);
        }

        for (var i = 0; i < sprite.AllLayers.Count(); i++)
        {
            if (disguiseLayerIndex == null || i != disguiseLayerIndex.Value)
                SpriteSystem.LayerSetVisible((uid, sprite), i, true);
        }
    }
}

public enum DisguiseVisualLayers : byte
{
    Disguise
}
