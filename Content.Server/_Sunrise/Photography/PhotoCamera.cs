using System.Numerics;
using Content.Shared._Sunrise.Photography;

namespace Content.Server._Sunrise.Photography;

internal readonly record struct SceneLayer(PhotoLayer Layer, EntityUid Uid, bool Surface);

internal readonly record struct PhotoCamera(Vector2 Center, Angle Angle)
{
    public Vector2 Local(Vector2 world) => (-Angle).RotateVec(world - Center);
    public Vector2 World(Vector2 local) => Center + Angle.RotateVec(local);
    public Box2Rotated Bounds(int side) => new(new Box2(Center, Center).Enlarged(side / 2f), Angle, Center);

    public bool Contains(Vector2 world)
    {
        var point = Local(world) + new Vector2(PhotoSnapshot.HalfSide);
        var x = (int) MathF.Floor(point.X);
        var y = (int) MathF.Floor(point.Y);
        return x is >= 0 and < PhotoSnapshot.Side && y is >= 0 and < PhotoSnapshot.Side;
    }

    // При плавном смещении камеры стена может перекрывать несколько ячеек кадра.
    public bool IntersectsSurface(Vector2 world, Angle gridRotation)
    {
        var relative = gridRotation - Angle;
        var axis = Vector2.Abs(relative.RotateVec(Vector2.UnitX));
        var limit = (1 + axis.X + axis.Y) * 0.5f - 0.0001f;
        var center = Local(world);
        for (var y = -PhotoSnapshot.Side / 2; y <= PhotoSnapshot.Side / 2; y++)
        for (var x = -PhotoSnapshot.Side / 2; x <= PhotoSnapshot.Side / 2; x++)
        {
            var delta = center - new Vector2(x, y);
            var gridDelta = Vector2.Abs((-relative).RotateVec(delta));
            if (MathF.Abs(delta.X) < limit && MathF.Abs(delta.Y) < limit &&
                gridDelta.X < limit && gridDelta.Y < limit)
                return true;
        }

        return false;
    }
}
