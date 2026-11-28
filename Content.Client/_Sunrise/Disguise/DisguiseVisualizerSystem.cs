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

    private readonly Dictionary<EntityUid, HashSet<ISpriteLayer>> _previouslyVisibleLayers = new();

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
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            RemoveDisguise(ent.Owner, sprite);
        else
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

        if (!SpriteSystem.LayerMapTryGet((uid, sprite), DisguiseVisualLayers.Disguise, out var disguiseLayerIndex, false))
        {
            disguiseLayerIndex = SpriteSystem.LayerMapReserve((uid, sprite), DisguiseVisualLayers.Disguise);
        }

        var layerCount = sprite.AllLayers.Count();

        // Запоминаем только те слои, которые действительно были видимы до наложения маскировки.
        if (!_previouslyVisibleLayers.ContainsKey(uid))
        {
            var visibleSet = new HashSet<ISpriteLayer>();
            for (var i = 0; i < layerCount; i++)
            {
                if (i != disguiseLayerIndex && sprite[i].Visible)
                    visibleSet.Add(sprite[i]);
            }
            _previouslyVisibleLayers[uid] = visibleSet;
        }

        for (var i = 0; i < layerCount; i++)
        {
            if (i != disguiseLayerIndex)
                SpriteSystem.LayerSetVisible((uid, sprite), i, false);
        }

        var resolvedVisual = false;
        if (targetProto.TryComp(out SpriteComponent? protoSprite, _factory))
        {
            var protoLayer = protoSprite.AllLayers.FirstOrDefault();
            if (protoLayer != null && protoLayer.RsiState.IsValid)
            {
                var rsi = protoLayer.Rsi ?? protoSprite.BaseRSI;
                if (rsi != null)
                {
                    SpriteSystem.LayerSetRsi((uid, sprite), disguiseLayerIndex, rsi, protoLayer.RsiState);
                    resolvedVisual = true;
                }
                else if (protoLayer.Texture != null)
                {
                    SpriteSystem.LayerSetTexture((uid, sprite), disguiseLayerIndex, protoLayer.Texture);
                    resolvedVisual = true;
                }
            }
        }

        // У IconSmooth-сущностей (например, TableWood/TableBrass) Sprite-слоёв в прототипе нет — берём иконку из IconComponent.
        if (!resolvedVisual && targetProto.TryComp(out IconComponent? protoIcon, _factory) && protoIcon.Icon != null)
        {
            SpriteSystem.LayerSetSprite((uid, sprite), disguiseLayerIndex, protoIcon.Icon);
            resolvedVisual = true;
        }

        if (!resolvedVisual && protoSprite?.BaseRSI != null)
        {
            if (protoSprite.BaseRSI.TryGetState("full", out _))
            {
                SpriteSystem.LayerSetRsi((uid, sprite), disguiseLayerIndex, protoSprite.BaseRSI, "full");
                resolvedVisual = true;
            }
            else if (protoSprite.BaseRSI.TryGetState("icon", out _))
            {
                SpriteSystem.LayerSetRsi((uid, sprite), disguiseLayerIndex, protoSprite.BaseRSI, "icon");
                resolvedVisual = true;
            }
        }

        if (!resolvedVisual)
        {
            SpriteSystem.LayerSetTexture((uid, sprite), disguiseLayerIndex, SpriteSystem.GetPrototypeIcon(targetProto).Default);
        }

        SpriteSystem.LayerSetColor((uid, sprite), disguiseLayerIndex, Color.White);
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
        // Индексы меняются при вставке и удалении слоёв; восстанавливаем сохранившиеся объекты слоёв.
        for (var i = 0; i < layerCount; i++)
        {
            if (i != disguiseLayerIndex && previouslyVisible.Contains(sprite[i]))
                SpriteSystem.LayerSetVisible((uid, sprite), i, true);
        }
    }
}

public enum DisguiseVisualLayers : byte
{
    Disguise
}
