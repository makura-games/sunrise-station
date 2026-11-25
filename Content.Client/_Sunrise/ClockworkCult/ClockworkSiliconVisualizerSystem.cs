using Content.Client.Silicons.Borgs;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Renders clockwork visuals for converted cyborgs and converted station AI cores.
/// </summary>
public sealed partial class ClockworkSiliconVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private enum ClockworkAiCoreLayers : byte
    {
        Frame,
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkBorgComponent, ComponentStartup>(OnBorgStartup, after: [typeof(BorgSwitchableTypeSystem)]);
        SubscribeLocalEvent<ClockworkBorgComponent, AfterAutoHandleStateEvent>(OnBorgState, after: [typeof(BorgSwitchableTypeSystem)]);
        SubscribeLocalEvent<ClockworkBorgComponent, ComponentShutdown>(OnBorgShutdown);
        SubscribeLocalEvent<ClockworkBorgComponent, AppearanceChangeEvent>(OnBorgAppearance, after: [typeof(BorgSystem)]);
        SubscribeLocalEvent<ClockworkBorgComponent, EntInsertedIntoContainerMessage>(OnBorgContainerChanged, after: [typeof(BorgSystem)]);
        SubscribeLocalEvent<ClockworkBorgComponent, EntRemovedFromContainerMessage>(OnBorgContainerChanged, after: [typeof(BorgSystem)]);

        SubscribeLocalEvent<ClockworkConvertedAiCoreComponent, ComponentStartup>(OnAiCoreStartup);
        SubscribeLocalEvent<ClockworkConvertedAiCoreComponent, AfterAutoHandleStateEvent>(OnAiCoreState);
        SubscribeLocalEvent<ClockworkConvertedAiCoreComponent, ComponentShutdown>(OnAiCoreShutdown);
    }

    private void OnBorgStartup(Entity<ClockworkBorgComponent> ent, ref ComponentStartup args)
    {
        ConfigureSpriteMovement(ent);
        UpdateBorgVisuals(ent);
    }

    private void OnBorgState(Entity<ClockworkBorgComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ConfigureSpriteMovement(ent);
        UpdateBorgVisuals(ent);
    }

    private void OnBorgShutdown(Entity<ClockworkBorgComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement))
            return;

        spriteMovement.NoMovementLayers.Remove("movement");
        spriteMovement.MovementLayers.Remove("movement");
    }

    private void OnBorgAppearance(Entity<ClockworkBorgComponent> ent, ref AppearanceChangeEvent args)
    {
        UpdateBorgVisuals(ent);
    }

    private void OnBorgContainerChanged(Entity<ClockworkBorgComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        UpdateBorgVisuals(ent);
    }

    private void OnBorgContainerChanged(Entity<ClockworkBorgComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        UpdateBorgVisuals(ent);
    }

    private void ConfigureSpriteMovement(Entity<ClockworkBorgComponent> ent)
    {
        if (!TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement))
            return;

        spriteMovement.NoMovementLayers.Clear();
        spriteMovement.NoMovementLayers["movement"] = new PrototypeLayerData
        {
            RsiPath = ent.Comp.SpriteRsiPath.ToString(),
            State = ent.Comp.BodyState,
        };
        spriteMovement.MovementLayers.Clear();
        spriteMovement.MovementLayers["movement"] = new PrototypeLayerData
        {
            RsiPath = ent.Comp.SpriteRsiPath.ToString(),
            State = ent.Comp.MovementState,
        };
    }

    private void UpdateBorgVisuals(Entity<ClockworkBorgComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        if (!_sprite.LayerMapTryGet((ent.Owner, sprite), BorgVisualLayers.Body, out var bodyLayer, false))
        {
            bodyLayer = 0;
            var hasLayers = false;
            foreach (var _ in sprite.AllLayers)
            {
                hasLayers = true;
                break;
            }

            if (!hasLayers)
                bodyLayer = _sprite.LayerMapReserve((ent.Owner, sprite), BorgVisualLayers.Body);
            else
                _sprite.LayerMapSet((ent.Owner, sprite), BorgVisualLayers.Body, bodyLayer);
        }

        var isMoving = TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement) && spriteMovement.IsMoving;
        _sprite.LayerSetData((ent.Owner, sprite), bodyLayer, new PrototypeLayerData
        {
            RsiPath = ent.Comp.SpriteRsiPath.ToString(),
            State = isMoving ? ent.Comp.MovementState : ent.Comp.BodyState,
            Visible = true,
        });

        if (!_sprite.LayerMapTryGet((ent.Owner, sprite), "movement", out _, false))
            _sprite.LayerMapSet((ent.Owner, sprite), "movement", bodyLayer);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), BorgVisualLayers.Light, out var lightLayer, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), lightLayer, false);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), BorgVisualLayers.LightStatus, out var statusLayer, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), statusLayer, false);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), "light", out var stringLightLayer, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), stringLightLayer, false);
    }

    private void OnAiCoreStartup(Entity<ClockworkConvertedAiCoreComponent> ent, ref ComponentStartup args)
    {
        UpdateAiCoreVisuals(ent);
    }

    private void OnAiCoreState(Entity<ClockworkConvertedAiCoreComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateAiCoreVisuals(ent);
    }

    private void OnAiCoreShutdown(Entity<ClockworkConvertedAiCoreComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        _sprite.RemoveLayer((ent.Owner, sprite), ClockworkAiCoreLayers.Frame, logMissing: false);
    }

    private void UpdateAiCoreVisuals(Entity<ClockworkConvertedAiCoreComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var layer = _sprite.LayerMapReserve((ent.Owner, sprite), ClockworkAiCoreLayers.Frame);
        _sprite.LayerSetData((ent.Owner, sprite), layer, new PrototypeLayerData
        {
            RsiPath = ent.Comp.OverlayRsiPath.ToString(),
            State = ent.Comp.OverlayState,
            Visible = true,
        });
    }
}
