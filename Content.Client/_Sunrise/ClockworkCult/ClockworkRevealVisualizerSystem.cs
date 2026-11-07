using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Renders visual effects for revealed clockwork cultists, such as glowing arms and halos.
/// </summary>
public sealed partial class ClockworkRevealVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private InventorySystem _inventory = default!;

    private static readonly ResPath RevealRsiPath = new("/Textures/_Sunrise/ClockworkCult/Effects/clockwork_reveal.rsi");
    private static readonly Color GlowColor = Color.FromHex("#ffb700");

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
        SubscribeLocalEvent<ClockworkRevealedComponent, DidEquipEvent>(OnEquip);
        SubscribeLocalEvent<ClockworkRevealedComponent, DidUnequipEvent>(OnUnequip);
    }

    private void OnStartup(EntityUid uid, ClockworkRevealedComponent component, ComponentStartup args)
    {
        UpdateVisuals(uid);
    }

    private void OnShutdown(EntityUid uid, ClockworkRevealedComponent component, ComponentShutdown args)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        _sprite.RemoveLayer((uid, sprite), RevealLayers.LeftArm, logMissing: false);
        _sprite.RemoveLayer((uid, sprite), RevealLayers.RightArm, logMissing: false);
        _sprite.RemoveLayer((uid, sprite), RevealLayers.Halo, logMissing: false);
    }

    private void OnEquip(EntityUid uid, ClockworkRevealedComponent component, DidEquipEvent args)
    {
        if (args.Slot == "outerClothing")
            UpdateVisuals(uid);
    }

    private void OnUnequip(EntityUid uid, ClockworkRevealedComponent component, DidUnequipEvent args)
    {
        if (args.Slot == "outerClothing")
            UpdateVisuals(uid);
    }

    public void UpdateVisuals(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var hasHands = HasComp<HandsComponent>(uid) && HasComp<HumanoidProfileComponent>(uid);

        var leftLayer = _sprite.LayerMapReserve((uid, sprite), RevealLayers.LeftArm);
        _sprite.LayerSetRsi((uid, sprite), leftLayer, RevealRsiPath);
        _sprite.LayerSetRsiState((uid, sprite), leftLayer, "clocked_l_arm");
        _sprite.LayerSetColor((uid, sprite), leftLayer, GlowColor);
        sprite.LayerSetShader(leftLayer, "unshaded");
        _sprite.LayerSetVisible((uid, sprite), leftLayer, hasHands);

        var rightLayer = _sprite.LayerMapReserve((uid, sprite), RevealLayers.RightArm);
        _sprite.LayerSetRsi((uid, sprite), rightLayer, RevealRsiPath);
        _sprite.LayerSetRsiState((uid, sprite), rightLayer, "clocked_r_arm");
        _sprite.LayerSetColor((uid, sprite), rightLayer, GlowColor);
        sprite.LayerSetShader(rightLayer, "unshaded");
        _sprite.LayerSetVisible((uid, sprite), rightLayer, hasHands);

        var hasArmorOrRobe = false;
        if (_inventory.TryGetSlotEntity(uid, "outerClothing", out var outerClothing))
        {
            var protoId = MetaData(outerClothing.Value).EntityPrototype?.ID ?? string.Empty;
            if (protoId.Contains("Cuirass", StringComparison.OrdinalIgnoreCase) ||
                protoId.Contains("Robe", StringComparison.OrdinalIgnoreCase) ||
                protoId.Contains("Clockwork", StringComparison.OrdinalIgnoreCase))
            {
                hasArmorOrRobe = true;
            }
        }

        var haloLayer = _sprite.LayerMapReserve((uid, sprite), RevealLayers.Halo);
        _sprite.LayerSetRsi((uid, sprite), haloLayer, RevealRsiPath);
        _sprite.LayerSetRsiState((uid, sprite), haloLayer, "halo");
        _sprite.LayerSetColor((uid, sprite), haloLayer, GlowColor);
        sprite.LayerSetShader(haloLayer, "unshaded");
        _sprite.LayerSetVisible((uid, sprite), haloLayer, hasArmorOrRobe);
    }
}
