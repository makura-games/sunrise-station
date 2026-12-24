using Content.Client.Inventory;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Antags.Abductor;

/// <summary>
/// Отображает внешний вид снимка вместо тела и экипировки агента.
/// </summary>
public sealed partial class AbductorProjectionSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    private readonly Dictionary<EntityUid, bool> _hidden = new();
    private readonly HashSet<EntityUid> _copied = new();
    private readonly Dictionary<EntityUid, HashSet<string>> _handLayers = new();
    private readonly HashSet<EntityUid> _handsDirty = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbductorDisguisedComponent, ComponentStartup>(OnHideWearer);
        SubscribeLocalEvent<AbductorDisguisedComponent, ComponentShutdown>(OnShowWearer);
        SubscribeLocalEvent<AbductorProjectionSourceComponent, ComponentStartup>(OnHideSource);
        SubscribeLocalEvent<AbductorProjectionSourceComponent, ComponentShutdown>(OnShowSource);
        SubscribeLocalEvent<AbductorProjectionSourceComponent, AppearanceChangeEvent>(OnSourceAppearanceChanged);
        SubscribeLocalEvent<AbductorProjectionComponent, ComponentShutdown>(OnProjectionShutdown);
        SubscribeLocalEvent<ItemComponent, HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
    }

    private void OnHideWearer(Entity<AbductorDisguisedComponent> ent, ref ComponentStartup args) => Hide(ent.Owner);
    private void OnShowWearer(Entity<AbductorDisguisedComponent> ent, ref ComponentShutdown args) => Show(ent.Owner);
    private void OnHideSource(Entity<AbductorProjectionSourceComponent> ent, ref ComponentStartup args) => Hide(ent.Owner);
    private void OnShowSource(Entity<AbductorProjectionSourceComponent> ent, ref ComponentShutdown args) => Show(ent.Owner);
    private void OnProjectionShutdown(Entity<AbductorProjectionComponent> ent, ref ComponentShutdown args)
    {
        _copied.Remove(ent.Owner);
        _handLayers.Remove(ent.Owner);
        _handsDirty.Remove(ent.Owner);
    }

    private void OnHeldVisualsUpdated(Entity<ItemComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        if (TryComp<AbductorDisguisedComponent>(args.User, out var disguise))
            _handsDirty.Add(disguise.Projection);
    }

    private void OnSourceAppearanceChanged(Entity<AbductorProjectionSourceComponent> ent, ref AppearanceChangeEvent args)
        => _copied.Remove(Transform(ent).ParentUid);

    private void Hide(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        _hidden.TryAdd(uid, sprite.Visible);
        if (sprite.Visible)
            _sprites.SetVisible((uid, sprite), false);
    }

    private void Show(EntityUid uid)
    {
        if (_hidden.Remove(uid, out var visible) && TryComp<SpriteComponent>(uid, out var sprite))
            _sprites.SetVisible((uid, sprite), visible);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var wearers = EntityQueryEnumerator<AbductorDisguisedComponent>();
        while (wearers.MoveNext(out var uid, out _))
            Hide(uid);

        var sources = EntityQueryEnumerator<AbductorProjectionSourceComponent>();
        while (sources.MoveNext(out var uid, out _))
            Hide(uid);

        var projections = EntityQueryEnumerator<AbductorProjectionComponent, SpriteComponent>();
        while (projections.MoveNext(out var uid, out var projection, out var sprite))
        {
            if (_copied.Contains(uid))
            {
                if (_handsDirty.Remove(uid))
                    UpdateProjectionHands(uid, sprite, projection.Wearer);
                continue;
            }
            if (!TryComp<SpriteComponent>(projection.Source, out var source))
                continue;

            _sprites.CopySprite((projection.Source, source), (uid, sprite));
            _sprites.SetVisible((uid, sprite), true);
            if (TryComp<InventorySlotsComponent>(uid, out var projectionSlots))
            {
                foreach (var keys in projectionSlots.VisualLayerKeys.Values)
                    keys.Clear();
            }
            if (TryComp<InventorySlotsComponent>(projection.Source, out var slots))
            {
                foreach (var keys in slots.VisualLayerKeys.Values)
                    foreach (var key in keys)
                        _sprites.RemoveLayer((uid, sprite), key, false);
            }

            if (TryComp<AppearanceComponent>(uid, out var appearance))
                _appearance.QueueUpdate(uid, appearance);
            _copied.Add(uid);
            _handsDirty.Remove(uid);
            UpdateProjectionHands(uid, sprite, projection.Wearer);
        }
    }

    private void UpdateProjectionHands(EntityUid projection, SpriteComponent sprite, EntityUid wearer)
    {
        if (!_handLayers.TryGetValue(projection, out var keys))
            _handLayers[projection] = keys = new HashSet<string>();

        foreach (var key in keys)
            _sprites.RemoveLayer((projection, sprite), key, false);
        keys.Clear();

        if (!TryComp<HandsComponent>(wearer, out var hands) || !hands.ShowInHands)
            return;

        foreach (var handId in _hands.EnumerateHands((wearer, hands)))
        {
            if (!_hands.TryGetHand((wearer, hands), handId, out var hand)
                || !_hands.TryGetHeldItem((wearer, hands), handId, out var held))
                continue;

            var ev = new GetInhandVisualsEvent(wearer, hand.Value.Location);
            RaiseLocalEvent(held.Value, ev);
            foreach (var (key, data) in ev.Layers)
            {
                if (!keys.Add(key))
                    continue;

                var index = _sprites.LayerMapReserve((projection, sprite), key);
                if (data.RsiPath == null && data.TexturePath == null && sprite[index].Rsi == null)
                {
                    if (TryComp<ItemComponent>(held, out var item) && item.RsiPath != null)
                        _sprites.LayerSetRsi((projection, sprite), index, new ResPath(item.RsiPath));
                    else if (TryComp<SpriteComponent>(held, out var itemSprite))
                        _sprites.LayerSetRsi((projection, sprite), index, itemSprite.BaseRSI);
                }
                _sprites.LayerSetData((projection, sprite), index, data);
            }
        }
    }
}
