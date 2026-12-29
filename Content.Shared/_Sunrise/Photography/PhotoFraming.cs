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
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private OccluderSystem _occluders = default!;
    private readonly List<RayCastResults> _hits = new();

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
