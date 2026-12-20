using Robust.Shared.Map.Components;
using Content.Shared.Silicons.StationAi;
using System.Numerics;
using Robust.Shared.Serialization;
using Robust.Shared.Physics;

namespace Content.Shared._Sunrise.Photography;

/// <summary>
/// КПК передаёт только дальность и ориентацию экрана. Направление и препятствия проверяет сервер.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct PhotoAim(float Distance, double ViewRotation)
{
    public const float MinDistance = 1f;
    public const float MaxDistance = 9f;
    public const float DefaultDistance = 2f;

    public bool Valid => Distance is >= MinDistance and <= MaxDistance && double.IsFinite(ViewRotation);
}

/// <summary>
/// Клиент рисует рамку по тем же правилам, по которым сервер независимо выбирает центр.
/// </summary>
public sealed partial class PhotoFraming : EntitySystem
{
    [Dependency] private SharedStationAiSystem _ai = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private OccluderSystem _occluders = default!;
    private readonly List<RayCastResults> _hits = new();

    public bool TryGetAiEye(EntityUid brain, out EntityUid eye, out EntityUid grid)
    {
        eye = grid = default;
        if (!HasComp<StationAiHeldComponent>(brain) || !_ai.TryGetCore(brain, out var core) ||
            core.Comp is not { Remote: true, RemoteEntity: { } target } ||
            TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
            !TryComp<EyeComponent>(brain, out var camera) || camera.Target != target ||
            Transform(core.Owner).GridUid is not { } station || Transform(target).MapID != Transform(station).MapID)
            return false;

        eye = target;
        grid = station;
        return true;
    }

    public bool HasAiSignal(EntityUid brain, EntityUid grid, Vector2i tile) =>
        TryComp<BroadphaseComponent>(grid, out var broadphase) && TryComp<MapGridComponent>(grid, out var mapGrid) &&
        EntityManager.System<StationAiVisionSystem>().IsAccessible((grid, broadphase, mapGrid), tile, viewer: brain);

    public Vector2 GetCameraPosition(EntityUid source, float distance = PhotoAim.DefaultDistance, bool cardinal = true)
    {
        var xform = Transform(source);
        var position = _transform.GetWorldPosition(source);
        var rotation = _transform.GetWorldRotation(source);
        if (cardinal)
        {
            var grid = xform.GridUid is { } uid ? _transform.GetWorldRotation(uid) : Angle.Zero;
            rotation = grid + (rotation - grid).RoundToCardinalAngle();
        }

        var direction = rotation.RotateVec(-Vector2.UnitY);
        _hits.Clear();
        // Дальность ограничивают только препятствия для обзора.
        _occluders.IntersectRay(_hits, xform.MapID, new Ray(position, direction), distance,
            source, static (entity, viewer) => entity.Owner == viewer);
        foreach (var hit in _hits)
        {
            distance = Math.Min(distance, Math.Max(0.1f, hit.Distance - 0.2f));
        }

        return position + direction * distance;
    }

    public Vector2i TileAt(EntityUid grid, Vector2 world)
    {
        var local = Vector2.Transform(world, _transform.GetInvWorldMatrix(grid));
        return new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y));
    }
}
