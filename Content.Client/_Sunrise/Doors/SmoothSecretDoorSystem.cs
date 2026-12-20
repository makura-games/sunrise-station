using Content.Client.Doors;
using Content.Client.IconSmoothing;
using Content.Shared.Doors.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Doors;
using Robust.Client.GameObjects;
using static Robust.Client.GameObjects.SpriteComponent;

namespace Content.Client._Sunrise.Doors;

/// <summary>
/// Обновляет слои и смещение направления потайных дверей с угловым сглаживанием.
/// </summary>
public sealed partial class SmoothSecretDoorSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IconSmoothSystem _iconSmooth = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<IconSmoothComponent> _iconSmoothQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SmoothSecretDoorComponent, AppearanceChangeEvent>(OnAppearanceChange, after: [typeof(DoorSystem)]);
        SubscribeLocalEvent<SmoothSecretDoorComponent, IconSmoothUpdatedEvent>(OnIconSmoothUpdated);
    }

    private void OnAppearanceChange(Entity<SmoothSecretDoorComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite != null)
            UpdateDoorLayers(ent, args.Sprite, args.Component);
    }

    private void OnIconSmoothUpdated(Entity<SmoothSecretDoorComponent> ent, ref IconSmoothUpdatedEvent args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            UpdateDoorLayers(ent, sprite);
    }

    private void UpdateDoorLayers(Entity<SmoothSecretDoorComponent> ent, SpriteComponent sprite, AppearanceComponent? appearance = null)
    {
        if (!_doorQuery.HasComp(ent.Owner)
            || !_iconSmoothQuery.TryComp(ent.Owner, out var smooth) || smooth.Mode != IconSmoothingMode.Corners
            || (TryComp<DisguisableComponent>(ent.Owner, out var disguise) && disguise.ActiveDisguise != null)
            || !_sprite.LayerMapTryGet((ent.Owner, sprite), DoorVisualLayers.Base, out var doorLayer, false))
            return;

        if (!_appearance.TryGetData<DoorState>(ent, DoorVisuals.State, out var state, appearance))
            state = DoorState.Closed;

        var closed = state == DoorState.Closed;
        _sprite.LayerSetVisible((ent.Owner, sprite), doorLayer, !closed);
        var (vertical, horizontal) = _iconSmooth.SetCornerLayersVisible((ent.Owner, smooth, sprite), closed);
        if (!closed && _xformQuery.TryComp(ent.Owner, out var xform))
        {
            var isEntityVertical = xform.LocalRotation.GetCardinalDir() is Direction.East or Direction.West;
            var flip = (vertical && !horizontal && !isEntityVertical)
                || (horizontal && !vertical && isEntityVertical);
            _sprite.LayerSetDirOffset((ent.Owner, sprite), doorLayer, flip ? DirectionOffset.Clockwise : DirectionOffset.None);
        }
    }
}
