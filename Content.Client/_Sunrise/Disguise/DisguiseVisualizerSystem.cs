using System.Linq;
using Content.Shared._Sunrise.Disguise;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Disguise;

/// <summary>
/// Client-side visualizer that swaps an entity's visible sprite layers for a disguised prototype layer
/// and restores only the layers that were visible prior to disguising.
/// </summary>
public sealed partial class DisguiseVisualizerSystem : VisualizerSystem<DisguisableComponent>
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly Dictionary<EntityUid, HashSet<int>> _previouslyVisibleLayers = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DisguisableComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _previouslyVisibleLayers.Clear();
    }

    private void OnShutdown(Entity<DisguisableComponent> ent, ref ComponentShutdown args)
    {
        _previouslyVisibleLayers.Remove(ent.Owner);
    }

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

        var layerCount = sprite.AllLayers.Count();

        // Запоминаем только те слои, которые действительно были видимы до наложения маскировки.
        if (!_previouslyVisibleLayers.ContainsKey(uid))
        {
            var visibleSet = new HashSet<int>();
            for (var i = 0; i < layerCount; i++)
            {
                if (i != disguiseLayerIndex && sprite[i].Visible)
                    visibleSet.Add(i);
            }
            _previouslyVisibleLayers[uid] = visibleSet;
        }

        for (var i = 0; i < layerCount; i++)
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

        if (!_previouslyVisibleLayers.Remove(uid, out var previouslyVisible))
            return;

        var layerCount = sprite.AllLayers.Count();
        foreach (var layerIdx in previouslyVisible)
        {
            if (layerIdx >= 0 && layerIdx < layerCount && (disguiseLayerIndex == null || layerIdx != disguiseLayerIndex.Value))
                SpriteSystem.LayerSetVisible((uid, sprite), layerIdx, true);
        }
    }
}

public enum DisguiseVisualLayers : byte
{
    Disguise
}
