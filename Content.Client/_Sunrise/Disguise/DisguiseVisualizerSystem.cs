using System.Linq;
using Content.Shared._Sunrise.Disguise;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Disguise;

/// <summary>
/// Заменяет видимые слои спрайта слоями прототипа маскировки
/// и восстанавливает только слои, видимые до маскировки.
/// </summary>
public sealed partial class DisguiseVisualizerSystem : VisualizerSystem<DisguisableComponent>
{
    private sealed class Mask(string prototype, HashSet<ISpriteLayer> originals)
    {
        public readonly string Prototype = prototype;
        public readonly HashSet<ISpriteLayer> Originals = originals;
        public readonly List<ISpriteLayer> Layers = new();
    }

    private readonly Dictionary<EntityUid, Mask> _masks = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DisguisableComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _masks.Clear();
    }

    private void OnShutdown(Entity<DisguisableComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            RemoveDisguise(ent.Owner, sprite);
        else
            _masks.Remove(ent.Owner);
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
            ApplyDisguise(uid, sprite, component, protoId);
        }
        else
        {
            RemoveDisguise(uid, sprite);
        }
    }

    private void ApplyDisguise(EntityUid uid, SpriteComponent sprite, DisguisableComponent component, string protoId)
    {
        if (!ProtoMan.TryIndex<EntityPrototype>(protoId, out var prototype))
            return;

        if (_masks.TryGetValue(uid, out var current) && current.Prototype != protoId)
            RemoveDisguise(uid, sprite);

        if (!_masks.TryGetValue(uid, out var mask))
        {
            mask = new Mask(protoId, sprite.AllLayers.Where(layer => layer.Visible).ToHashSet());
            _masks.Add(uid, mask);

            if (component.DisguiseIcons.TryGetValue(protoId, out var icon))
            {
                mask.Layers.Add(sprite[SpriteSystem.AddLayer((uid, sprite), icon)]);
            }
            else if (component.DisguiseLayers.TryGetValue(protoId, out var layers) && layers.Count > 0)
            {
                foreach (var layer in layers)
                    mask.Layers.Add(sprite[SpriteSystem.AddLayer((uid, sprite), layer, null)]);
            }
            else
            {
                var texture = SpriteSystem.GetPrototypeIcon(prototype);
                var index = texture is RSI.State state
                    ? SpriteSystem.AddRsiLayer((uid, sprite), state.StateId, state.RSI)
                    : SpriteSystem.AddTextureLayer((uid, sprite), texture.Default);

                mask.Layers.Add(sprite[index]);
            }
        }

        var count = sprite.AllLayers.Count();
        for (var i = 0; i < count; i++)
            SpriteSystem.LayerSetVisible((uid, sprite), i, mask.Layers.Contains(sprite[i]));
    }

    private void RemoveDisguise(EntityUid uid, SpriteComponent sprite)
    {
        if (!_masks.Remove(uid, out var mask))
            return;

        // Другие визуализаторы могут сдвигать индексы слоёв во время маскировки.
        for (var i = sprite.AllLayers.Count() - 1; i >= 0; i--)
        {
            if (mask.Layers.Contains(sprite[i]))
                SpriteSystem.RemoveLayer((uid, sprite), i);
            else if (mask.Originals.Contains(sprite[i]))
                SpriteSystem.LayerSetVisible((uid, sprite), i, true);
        }

        // После снятия маски другие визуализаторы должны применить текущее состояние поверх исходных слоёв.
        if (!TerminatingOrDeleted(uid) && TryComp<AppearanceComponent>(uid, out var appearance))
            AppearanceSystem.QueueUpdate(uid, appearance);
    }
}
