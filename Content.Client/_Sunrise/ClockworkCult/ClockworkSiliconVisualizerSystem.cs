using System.Diagnostics.CodeAnalysis;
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
    [Dependency] private AppearanceSystem _appearance = default!;

    private const string MovementLayer = "clockwork-movement";
    private static readonly BorgVisualLayers[] ChassisLayerKeys =
        [BorgVisualLayers.Body, BorgVisualLayers.Light, BorgVisualLayers.LightStatus];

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

        SubscribeLocalEvent<ClockworkBorgChassisVisualsComponent, ComponentInit>(OnChassisVisualsInit);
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
        UpdateBorgVisuals(ent);
    }

    private void OnBorgState(Entity<ClockworkBorgComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateBorgVisuals(ent);
    }

    private void OnBorgShutdown(Entity<ClockworkBorgComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement))
        {
            spriteMovement.NoMovementLayers.Remove(MovementLayer);
            spriteMovement.MovementLayers.Remove(MovementLayer);
        }

        TryComp<SpriteComponent>(ent.Owner, out var sprite);
        if (TryComp<ClockworkBorgVisualStateComponent>(ent.Owner, out var visual))
        {
            if (sprite != null)
            {
                var index = 0;
                foreach (var layer in sprite.AllLayers)
                {
                    if (visual.HiddenLayers.TryGetValue(layer, out var visible))
                        _sprite.LayerSetVisible((ent.Owner, sprite), index, visible);
                    index++;
                }
            }
            visual.HiddenLayers.Clear();
            if (!TerminatingOrDeleted(ent.Owner))
                RemComp<ClockworkBorgVisualStateComponent>(ent.Owner);
        }

        if (sprite == null)
            return;

        _sprite.LayerMapRemove((ent.Owner, sprite), MovementLayer);
        _sprite.RemoveLayer((ent.Owner, sprite), ClockworkBorgLayers.Body, logMissing: false);
        if (TryComp<AppearanceComponent>(ent.Owner, out var appearance))
            _appearance.QueueUpdate(ent.Owner, appearance);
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

    private void OnChassisVisualsInit(Entity<ClockworkBorgChassisVisualsComponent> ent, ref ComponentInit args)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        CaptureChassisLayers(ent, sprite);
    }

    private void CaptureChassisLayers(Entity<ClockworkBorgChassisVisualsComponent> ent, SpriteComponent sprite)
    {
        var layers = EnsureComp<ClockworkBorgChassisLayersComponent>(ent.Owner);
        layers.Layers.Clear();
        foreach (var (key, index) in ent.Comp.ReplacedLayers)
        {
            if (_sprite.TryGetLayer((ent.Owner, sprite), index, out var layer, logMissing: false))
            {
                _sprite.LayerMapSet((ent.Owner, sprite), key, index);
                layers.Layers[key] = layer;
            }
        }

        foreach (var key in ChassisLayerKeys)
        {
            if (_sprite.TryGetLayer((ent.Owner, sprite), key, out var layer, logMissing: false))
                layers.Layers[key] = layer;
        }
    }

    private bool TryGetChassisLayer(Entity<SpriteComponent> ent, object key,
        [NotNullWhen(true)] out SpriteComponent.Layer? layer)
    {
        layer = null;
        return key switch
        {
            string text => _sprite.TryGetLayer(ent.AsNullable(), text, out layer, logMissing: false),
            Enum value => _sprite.TryGetLayer(ent.AsNullable(), value, out layer, logMissing: false),
            _ => false,
        };
    }

    private void RebindChassisLayers(Entity<SpriteComponent> ent, ClockworkBorgChassisLayersComponent chassis)
    {
        // Полный обход нужен только при сбросе спрайта или его карты слоёв.
        var found = false;
        var index = 0;
        foreach (var layer in ent.Comp.AllLayers)
        {
            foreach (var (key, original) in chassis.Layers)
            {
                if (!ReferenceEquals(layer, original))
                    continue;

                found = true;
                if (key is string text)
                    _sprite.LayerMapSet(ent.AsNullable(), text, index);
                else if (key is Enum value)
                    _sprite.LayerMapSet(ent.AsNullable(), value, index);
            }
            index++;
        }

        if (!found && TryComp<ClockworkBorgChassisVisualsComponent>(ent.Owner, out var config))
            CaptureChassisLayers((ent.Owner, config), ent.Comp);
    }

    private bool ConfigureSpriteMovement(Entity<ClockworkBorgComponent> ent, ClockworkBorgVisualStateComponent visual,
        SpriteMovementComponent? spriteMovement)
    {
        var changed = visual.RsiPath != ent.Comp.SpriteRsiPath ||
            visual.BodyState != ent.Comp.BodyState || visual.MovementState != ent.Comp.MovementState;
        if (changed)
        {
            visual.RsiPath = ent.Comp.SpriteRsiPath;
            visual.BodyState = ent.Comp.BodyState;
            visual.MovementState = ent.Comp.MovementState;
            visual.IdleData = new PrototypeLayerData
            {
                RsiPath = ent.Comp.SpriteRsiPath.ToString(),
                State = ent.Comp.BodyState,
                Visible = true,
            };
            visual.MovingData = new PrototypeLayerData
            {
                RsiPath = ent.Comp.SpriteRsiPath.ToString(),
                State = ent.Comp.MovementState,
                Visible = true,
            };
        }

        if (spriteMovement != null)
        {
            // Смена типа шасси может очистить таблицы движения, сохранив сам компонент.
            spriteMovement.NoMovementLayers[MovementLayer] = visual.IdleData!;
            spriteMovement.MovementLayers[MovementLayer] = visual.MovingData!;
        }
        return changed;
    }

    private void UpdateBorgVisuals(Entity<ClockworkBorgComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var visual = EnsureComp<ClockworkBorgVisualStateComponent>(ent.Owner);
        var bodyChanged = !ReferenceEquals(visual.Sprite, sprite) ||
            !_sprite.TryGetLayer((ent.Owner, sprite), ClockworkBorgLayers.Body, out var previousBody, logMissing: false) ||
            !ReferenceEquals(visual.BodyLayer, previousBody);
        if (bodyChanged && TryComp<ClockworkBorgChassisLayersComponent>(ent.Owner, out var originalLayers))
            RebindChassisLayers((ent.Owner, sprite), originalLayers);
        var bodyLayer = _sprite.LayerMapReserve((ent.Owner, sprite), ClockworkBorgLayers.Body);
        visual.Sprite = sprite;
        visual.BodyLayer = sprite[bodyLayer];
        TryComp<SpriteMovementComponent>(ent.Owner, out var spriteMovement);
        var isMoving = spriteMovement?.IsMoving == true;
        if (ConfigureSpriteMovement(ent, visual, spriteMovement) || bodyChanged || visual.IsMoving == null)
        {
            _sprite.LayerSetData((ent.Owner, sprite), bodyLayer, isMoving ? visual.MovingData! : visual.IdleData!);
        }
        else if (visual.IsMoving != isMoving)
            _sprite.LayerSetRsiState((ent.Owner, sprite), bodyLayer, isMoving ? ent.Comp.MovementState : ent.Comp.BodyState);
        visual.IsMoving = isMoving;

        _sprite.LayerMapSet((ent.Owner, sprite), MovementLayer, bodyLayer);

        if (!TryComp<ClockworkBorgChassisLayersComponent>(ent.Owner, out var chassis))
            return;

        // Скрываем только явно выбранные слои шасси; чужие эффекты остаются независимыми.
        ISpriteLayer? goldEyesLayer = null;
        if (_appearance.TryGetData<bool>(ent.Owner, ClockworkBorgVisuals.GoldEyes, out var gold) && gold &&
            _sprite.TryGetLayer((ent.Owner, sprite), BorgVisualLayers.Light, out var eyes, logMissing: false))
        {
            goldEyesLayer = eyes;
        }

        foreach (var (key, original) in chassis.Layers)
        {
            if (!TryGetChassisLayer((ent.Owner, sprite), key, out var layer) ||
                !ReferenceEquals(layer, original) || ReferenceEquals(layer, goldEyesLayer))
                continue;

            visual.HiddenLayers.TryAdd(layer, layer.Visible);
            _sprite.LayerSetVisible(layer, false);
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
        if (!TerminatingOrDeleted(ent.Owner))
            RemComp<ClockworkAiCoreVisualStateComponent>(ent.Owner);
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        _sprite.RemoveLayer((ent.Owner, sprite), ClockworkAiCoreLayers.Frame, logMissing: false);
    }

    private void UpdateAiCoreVisuals(Entity<ClockworkConvertedAiCoreComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var visual = EnsureComp<ClockworkAiCoreVisualStateComponent>(ent.Owner);
        if (visual.RsiPath == ent.Comp.OverlayRsiPath && visual.State == ent.Comp.OverlayState &&
            _sprite.TryGetLayer((ent.Owner, sprite), ClockworkAiCoreLayers.Frame, out var existingFrame, logMissing: false) &&
            ReferenceEquals(visual.FrameLayer, existingFrame))
            return;

        var layer = _sprite.LayerMapReserve((ent.Owner, sprite), ClockworkAiCoreLayers.Frame);
        _sprite.LayerSetData((ent.Owner, sprite), layer, new PrototypeLayerData
        {
            RsiPath = ent.Comp.OverlayRsiPath.ToString(),
            State = ent.Comp.OverlayState,
            Visible = true,
        });
        visual.RsiPath = ent.Comp.OverlayRsiPath;
        visual.State = ent.Comp.OverlayState;
        visual.FrameLayer = sprite[layer];
    }
}
