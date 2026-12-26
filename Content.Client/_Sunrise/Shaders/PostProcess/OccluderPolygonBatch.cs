using System.Numerics;
using System.Runtime.InteropServices;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Physics;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Рисует полигоны окклюдеров в текущую цель отрисовки партиями треугольников.
/// </summary>
public sealed class OccluderPolygonBatch
{
    // Движок копирует вершины отрисовки на стек, поэтому партия небольшая.
    private const int MaxVertices = 4096;

    private readonly OccluderSystem _occluders;
    private readonly SharedTransformSystem _xform;
    private readonly List<Vector2> _vertices = new(MaxVertices);
    private readonly List<ushort> _indices = new(MaxVertices * 3 / 2);

    public OccluderPolygonBatch(IEntityManager entMan)
    {
        _occluders = entMan.System<OccluderSystem>();
        _xform = entMan.System<SharedTransformSystem>();
    }

    /// <summary>
    /// Рисует окклюдеры из области текущим шейдером. Вершины переводятся в пиксели цели на процессоре.
    /// </summary>
    public void Draw(DrawingHandleWorld handle, MapId mapId, Box2 worldBounds, Matrix3x2 worldToTarget)
    {
        handle.SetTransform(Matrix3x2.Identity);
        var state = new QueryState(this, handle, worldToTarget);
        _occluders.QueryAabb(ref state,
            static (ref QueryState state, in ComponentTreeEntry<OccluderComponent> entry) =>
            {
                state.Batch.Append(entry, ref state);
                return true;
            },
            mapId,
            worldBounds);
        Flush(handle);
    }

    private void Append(in ComponentTreeEntry<OccluderComponent> entry, ref QueryState state)
    {
        var polygon = entry.Component.Polygon;
        if (polygon.Length < 3)
            return;

        // Окклюдеры обычно лежат прямо на гриде или карте, матрица дерева у них общая.
        Matrix3x2 matrix;
        if (entry.Transform.ParentUid == entry.Component.TreeUid)
        {
            if (state.TreeUid != entry.Transform.ParentUid)
            {
                state.TreeUid = entry.Transform.ParentUid;
                state.TreeToTarget = Matrix3x2.Multiply(_xform.GetWorldMatrix(entry.Transform.ParentUid), state.WorldToTarget);
            }

            matrix = Matrix3x2.Multiply(entry.Transform.LocalMatrix, state.TreeToTarget);
        }
        else
        {
            matrix = Matrix3x2.Multiply(_xform.GetWorldMatrix(entry.Transform), state.WorldToTarget);
        }

        if (_vertices.Count + polygon.Length > MaxVertices)
            Flush(state.Handle);

        var indexBase = (ushort) _vertices.Count;
        foreach (var vertex in polygon)
        {
            _vertices.Add(Vector2.Transform(vertex, matrix));
        }

        for (var i = 1; i < polygon.Length - 1; i++)
        {
            _indices.Add(indexBase);
            _indices.Add((ushort) (indexBase + i));
            _indices.Add((ushort) (indexBase + i + 1));
        }
    }

    private void Flush(DrawingHandleWorld handle)
    {
        if (_vertices.Count == 0)
            return;

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList,
            CollectionsMarshal.AsSpan(_indices),
            CollectionsMarshal.AsSpan(_vertices),
            Color.White);

        _vertices.Clear();
        _indices.Clear();
    }

    private struct QueryState(OccluderPolygonBatch batch, DrawingHandleWorld handle, Matrix3x2 worldToTarget)
    {
        public readonly OccluderPolygonBatch Batch = batch;
        public readonly DrawingHandleWorld Handle = handle;
        public readonly Matrix3x2 WorldToTarget = worldToTarget;
        public EntityUid TreeUid = EntityUid.Invalid;
        public Matrix3x2 TreeToTarget = Matrix3x2.Identity;
    }
}
