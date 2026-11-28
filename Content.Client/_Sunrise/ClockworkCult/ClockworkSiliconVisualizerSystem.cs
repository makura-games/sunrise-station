using Content.Client.Silicons.Borgs;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Отображает заводных боргов и обращённые ядра ИИ, сохраняя исходные слои.
/// </summary>
public sealed partial class ClockworkSiliconVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<EntityUid, Dictionary<int, bool>> _hiddenBorgLayers = new();
    private const string MovementLayer = "clockwork-movement";

    private enum ClockworkBorgLayers : byte
    {
        Body,
    }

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
        if (TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement))
        {
            spriteMovement.NoMovementLayers.Remove(MovementLayer);
            spriteMovement.MovementLayers.Remove(MovementLayer);
        }

        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        if (_hiddenBorgLayers.Remove(ent.Owner, out var hidden))
        {
            foreach (var (index, visible) in hidden)
                _sprite.LayerSetVisible((ent.Owner, sprite), index, visible);
        }

        _sprite.LayerMapRemove((ent.Owner, sprite), MovementLayer);
        _sprite.RemoveLayer((ent.Owner, sprite), ClockworkBorgLayers.Body, logMissing: false);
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

        spriteMovement.NoMovementLayers[MovementLayer] = new PrototypeLayerData
        {
            RsiPath = ent.Comp.SpriteRsiPath.ToString(),
            State = ent.Comp.BodyState,
        };
        spriteMovement.MovementLayers[MovementLayer] = new PrototypeLayerData
        {
            RsiPath = ent.Comp.SpriteRsiPath.ToString(),
            State = ent.Comp.MovementState,
        };
    }

    private void UpdateBorgVisuals(Entity<ClockworkBorgComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var bodyLayer = _sprite.LayerMapReserve((ent.Owner, sprite), ClockworkBorgLayers.Body);
        var isMoving = TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement) && spriteMovement.IsMoving;
        _sprite.LayerSetData((ent.Owner, sprite), bodyLayer, new PrototypeLayerData
        {
            RsiPath = ent.Comp.SpriteRsiPath.ToString(),
            State = isMoving ? ent.Comp.MovementState : ent.Comp.BodyState,
            Visible = true,
        });

        _sprite.LayerMapSet((ent.Owner, sprite), MovementLayer, bodyLayer);

        // У старых шасси нет единого ключа тела: сохраняем видимость всех исходных слоёв.
        var layerIndex = 0;
        foreach (var _ in sprite.AllLayers)
        {
            if (layerIndex != bodyLayer)
                HideLayer(layerIndex);
            layerIndex++;
        }

        void HideLayer(int index)
        {
            if (!_hiddenBorgLayers.TryGetValue(ent.Owner, out var hidden))
            {
                hidden = new Dictionary<int, bool>();
                _hiddenBorgLayers.Add(ent.Owner, hidden);
            }
            hidden.TryAdd(index, sprite[index].Visible);
            _sprite.LayerSetVisible((ent.Owner, sprite), index, false);
        }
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
