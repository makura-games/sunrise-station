using System.Linq;
using Content.Shared._Sunrise.Disguise;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Disguise;

/// <summary>
/// Заменяет видимые слои спрайта слоем прототипа маскировки
/// и восстанавливает только слои, видимые до маскировки.
/// </summary>
public sealed partial class DisguiseVisualizerSystem : VisualizerSystem<DisguisableComponent>
{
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

        if (TryComp<DisguisableComponent>(uid, out var disguise) && disguise.DisguiseIcons.TryGetValue(protoId, out var icon))
            SpriteSystem.LayerSetSprite((uid, sprite), disguiseLayerIndex, icon);
        else if (targetProto.TryComp(out IconComponent? targetIcon, EntityManager.ComponentFactory))
            SpriteSystem.LayerSetSprite((uid, sprite), disguiseLayerIndex, targetIcon.Icon);
        else if (SpriteSystem.GetPrototypeIcon(targetProto) is RSI.State state)
            SpriteSystem.LayerSetSprite((uid, sprite), disguiseLayerIndex, new SpriteSpecifier.Rsi(state.RSI.Path, state.StateId.ToString()!));
        else
            SpriteSystem.LayerSetTexture((uid, sprite), disguiseLayerIndex, SpriteSystem.GetPrototypeIcon(targetProto).Default);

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
