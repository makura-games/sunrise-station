using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Отображает свечение рук при раскрытии энергии и нимбы при раскрытии экипажу.
/// </summary>
public sealed partial class ClockworkRevealVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkRevealedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkRevealedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ClockworkRevealedComponent, AfterAutoHandleStateEvent>(OnAfterAutoHandleState);
        SubscribeLocalEvent<ClockworkRevealedComponent, DidEquipEvent>(OnEquip);
        SubscribeLocalEvent<ClockworkRevealedComponent, DidUnequipEvent>(OnUnequip);
    }

    private void OnStartup(Entity<ClockworkRevealedComponent> ent, ref ComponentStartup args)
    {
        UpdateVisuals(ent);
    }

    private void OnShutdown(Entity<ClockworkRevealedComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<ClockworkRevealVisualStateComponent>(ent.Owner, out var state))
            return;

        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            RemoveOwnedLayers(ent.Owner, sprite, state);
        state.Layers.Clear();
        state.Sprite = null;
        if (!TerminatingOrDeleted(ent.Owner))
            RemComp<ClockworkRevealVisualStateComponent>(ent.Owner);
    }

    private void OnAfterAutoHandleState(Entity<ClockworkRevealedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateVisuals(ent);
    }

    private void OnEquip(Entity<ClockworkRevealedComponent> ent, ref DidEquipEvent args)
    {
        if (_prototypes.TryIndex(ent.Comp.VisualProfile, out var profile) &&
            (args.Slot == profile.GlovesSlot || args.Slot == profile.OuterClothingSlot))
            UpdateVisuals(ent);
    }

    private void OnUnequip(Entity<ClockworkRevealedComponent> ent, ref DidUnequipEvent args)
    {
        if (_prototypes.TryIndex(ent.Comp.VisualProfile, out var profile) &&
            (args.Slot == profile.GlovesSlot || args.Slot == profile.OuterClothingSlot))
            UpdateVisuals(ent);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<ClockworkRevealedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var revealed, out var sprite))
        {
            // Поздний или заменённый спрайт требует однократного восстановления слоёв.
            if (!TryComp<ClockworkRevealVisualStateComponent>(uid, out var state) ||
                !ReferenceEquals(state.Sprite, sprite))
                UpdateVisuals((uid, revealed));
        }
    }

    public void UpdateVisuals(Entity<ClockworkRevealedComponent> ent)
    {
        var uid = ent.Owner;
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (!_prototypes.TryIndex(ent.Comp.VisualProfile, out var profile))
        {
            if (TryComp<ClockworkRevealVisualStateComponent>(uid, out var previous))
            {
                RemoveOwnedLayers(uid, sprite, previous);
                previous.Profile = null;
            }
            return;
        }

        EnsureLayers(ent, sprite, profile);
        var isHumanoid = HasComp<HumanoidProfileComponent>(uid);
        var hasGloves = _inventory.TryGetSlotEntity(uid, profile.GlovesSlot, out _);
        var hideByOuter = _inventory.TryGetSlotEntity(uid, profile.OuterClothingSlot, out var outerEnt) &&
            HasComp<ClockworkHideGlowingArmsComponent>(outerEnt);
        var showArms = ent.Comp.PowerRevealed && isHumanoid && HasComp<HandsComponent>(uid) && !hasGloves && !hideByOuter;
        var showHalo = ent.Comp.CrewRevealed && isHumanoid;

        foreach (var key in profile.Layers.Keys)
        {
            _sprite.LayerSetVisible((uid, sprite), key,
                key == ClockworkRevealLayer.Halo ? showHalo : showArms);
        }
    }

    private void EnsureLayers(
        Entity<ClockworkRevealedComponent> ent,
        SpriteComponent sprite,
        ClockworkRevealVisualsPrototype profile)
    {
        var state = EnsureComp<ClockworkRevealVisualStateComponent>(ent.Owner);
        if (!ReferenceEquals(state.Sprite, sprite) || state.Profile != ent.Comp.VisualProfile)
        {
            RemoveOwnedLayers(ent.Owner, sprite, state);
            state.Sprite = sprite;
            state.Profile = ent.Comp.VisualProfile;
        }

        foreach (var (key, data) in profile.Layers)
        {
            if (_sprite.TryGetLayer((ent.Owner, sprite), key, out var existing, logMissing: false) &&
                state.Layers.TryGetValue(key, out var owned) && ReferenceEquals(existing, owned))
                continue;

            var index = _sprite.LayerMapReserve((ent.Owner, sprite), key);
            _sprite.LayerSetData((ent.Owner, sprite), index, data);
            state.Layers[key] = sprite[index];
        }
    }

    private void RemoveOwnedLayers(EntityUid uid, SpriteComponent sprite, ClockworkRevealVisualStateComponent state)
    {
        if (ReferenceEquals(state.Sprite, sprite))
        {
            foreach (var (key, owned) in state.Layers)
            {
                if (_sprite.TryGetLayer((uid, sprite), key, out var current, logMissing: false) &&
                    ReferenceEquals(current, owned))
                    _sprite.RemoveLayer((uid, sprite), key, logMissing: false);
            }
        }

        state.Layers.Clear();
    }
}
