using Content.Client.Doors;
using Content.Client.IconSmoothing;
using Content.Shared.Doors.Components;
using Content.Shared._Sunrise.Disguise;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using static Robust.Client.GameObjects.SpriteComponent;

namespace Content.Client._Sunrise.Doors;

/// <summary>
/// Updates sprite layers and direction offset for secret doors that use corner icon smoothing.
/// </summary>
public sealed partial class SmoothSecretDoorSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<IconSmoothComponent> _iconSmoothQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<IconSmoothComponent, AppearanceChangeEvent>(OnAppearanceChange, after: [typeof(DoorSystem)]);
    }

    private void OnAppearanceChange(Entity<IconSmoothComponent> entity, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null || !_doorQuery.HasComp(entity.Owner)
            || (TryComp<DisguisableComponent>(entity.Owner, out var disguise) && disguise.ActiveDisguise != null))
            return;

        if (!_appearance.TryGetData<DoorState>(entity, DoorVisuals.State, out var state, args.Component))
            state = DoorState.Closed;

        UpdateSmoothDoorLayers(entity.Owner, entity.Comp, args.Sprite, state);
    }

    private void UpdateSmoothDoorLayers(EntityUid uid, IconSmoothComponent iconSmooth, SpriteComponent sprite, DoorState state)
    {
        if (iconSmooth.Mode != IconSmoothingMode.Corners)
        {
            return;
        }

        if (!_sprite.LayerMapTryGet((uid, sprite), DoorVisualLayers.Base, out var doorLayerIdx, false))
            return;

        var closed = state == DoorState.Closed;
        _sprite.LayerSetVisible((uid, sprite), doorLayerIdx, !closed);
        foreach (var corner in Enum.GetValues<IconSmoothSystem.CornerLayers>())
        {
            if (_sprite.LayerMapTryGet((uid, sprite), corner, out var index, false))
                _sprite.LayerSetVisible((uid, sprite), index, closed);
        }

        if (!closed && _xformQuery.TryGetComponent(uid, out var xform)
            && xform.GridUid is { } gridUid
            && _gridQuery.TryGetComponent(gridUid, out var grid))
        {
            var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            var hasVertical = HasSmoothNeighbor(gridUid, grid, tile + new Vector2i(0, 1), iconSmooth.SmoothKey)
                || HasSmoothNeighbor(gridUid, grid, tile + new Vector2i(0, -1), iconSmooth.SmoothKey);
            var hasHorizontal = HasSmoothNeighbor(gridUid, grid, tile + new Vector2i(1, 0), iconSmooth.SmoothKey)
                || HasSmoothNeighbor(gridUid, grid, tile + new Vector2i(-1, 0), iconSmooth.SmoothKey);

            var isEntityVertical = xform.LocalRotation.GetCardinalDir() is Direction.East or Direction.West;
            var needFlip = (hasVertical && !hasHorizontal && !isEntityVertical)
                || (hasHorizontal && !hasVertical && isEntityVertical);
            _sprite.LayerSetDirOffset((uid, sprite), doorLayerIdx, needFlip ? DirectionOffset.Clockwise : DirectionOffset.None);
        }
    }

    private bool HasSmoothNeighbor(EntityUid gridUid, MapGridComponent grid, Vector2i tile, string? smoothKey)
    {
        foreach (var ent in _map.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (_iconSmoothQuery.TryGetComponent(ent, out var smooth)
                && smooth.Enabled
                && smooth.SmoothKey == smoothKey)
            {
                return true;
            }
        }

        return false;
    }
}
