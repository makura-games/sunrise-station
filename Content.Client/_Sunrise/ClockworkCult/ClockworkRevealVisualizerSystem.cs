using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Renders visual effects for revealed clockwork cultists: glowing arms on Power Reveal and halos on Crew Reveal.
/// </summary>
public sealed partial class ClockworkRevealVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private InventorySystem _inventory = default!;

    private const string RevealRsiPath = "/Textures/_Sunrise/ClockworkCult/Effects/clockwork_reveal.rsi";
    private const string GlovesSlot = "gloves";
    private const string OuterClothingSlot = "outerClothing";
    private static readonly Color GlowColor = Color.FromHex("#ffb700");
    private static readonly Vector2 HaloOffset = new(0f, 0.5f);

    private enum RevealLayers : byte
    {
        LeftArm,
        RightArm,
        Halo,
    }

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
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        _sprite.RemoveLayer((ent.Owner, sprite), RevealLayers.LeftArm, logMissing: false);
        _sprite.RemoveLayer((ent.Owner, sprite), RevealLayers.RightArm, logMissing: false);
        _sprite.RemoveLayer((ent.Owner, sprite), RevealLayers.Halo, logMissing: false);
    }

    private void OnAfterAutoHandleState(Entity<ClockworkRevealedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateVisuals(ent);
    }

    private void OnEquip(Entity<ClockworkRevealedComponent> ent, ref DidEquipEvent args)
    {
        if (args.Slot is GlovesSlot or OuterClothingSlot)
            UpdateVisuals(ent);
    }

    private void OnUnequip(Entity<ClockworkRevealedComponent> ent, ref DidUnequipEvent args)
    {
        if (args.Slot is GlovesSlot or OuterClothingSlot)
            UpdateVisuals(ent);
    }

    public void UpdateVisuals(Entity<ClockworkRevealedComponent> ent)
    {
        var uid = ent.Owner;
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var isHumanoid = HasComp<HumanoidProfileComponent>(uid);
        var hasGloves = _inventory.TryGetSlotEntity(uid, GlovesSlot, out _);
        var hideByOuter = _inventory.TryGetSlotEntity(uid, OuterClothingSlot, out var outerEnt) &&
            HasComp<ClockworkHideGlowingArmsComponent>(outerEnt);
        var showArms = ent.Comp.PowerRevealed && isHumanoid && HasComp<HandsComponent>(uid) && !hasGloves && !hideByOuter;
        var showHalo = ent.Comp.CrewRevealed && isHumanoid;

        var leftLayer = _sprite.LayerMapReserve((uid, sprite), RevealLayers.LeftArm);
        _sprite.LayerSetData((uid, sprite), leftLayer, new PrototypeLayerData
        {
            RsiPath = RevealRsiPath,
            State = "clocked_l_arm",
            Color = GlowColor,
            Shader = SpriteSystem.UnshadedId,
            Visible = showArms,
        });

        var rightLayer = _sprite.LayerMapReserve((uid, sprite), RevealLayers.RightArm);
        _sprite.LayerSetData((uid, sprite), rightLayer, new PrototypeLayerData
        {
            RsiPath = RevealRsiPath,
            State = "clocked_r_arm",
            Color = GlowColor,
            Shader = SpriteSystem.UnshadedId,
            Visible = showArms,
        });

        var haloLayer = _sprite.LayerMapReserve((uid, sprite), RevealLayers.Halo);
        _sprite.LayerSetData((uid, sprite), haloLayer, new PrototypeLayerData
        {
            RsiPath = RevealRsiPath,
            State = "halo",
            Color = GlowColor,
            Shader = SpriteSystem.UnshadedId,
            Offset = HaloOffset,
            Visible = showHalo,
        });
    }
}
