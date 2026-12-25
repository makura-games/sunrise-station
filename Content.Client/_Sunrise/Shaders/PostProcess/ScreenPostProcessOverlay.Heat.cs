using System.Numerics;
using System.Runtime.InteropServices;
using Content.Client.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

public sealed partial class ScreenPostProcessOverlay
{
    private static readonly ProtoId<ShaderPrototype> HeatBlobShader = "SunriseHeatBlob";

    private const float HeatScale = 0.25f;

    /// <summary>
    /// Радиус горячего воздуха вокруг горящего тайла, в тайлах.
    /// </summary>
    private const float FireHeatRadius = 1.4f;

    /// <summary>
    /// Радиус горячего воздуха вокруг горящей сущности, в тайлах.
    /// </summary>
    private const float BurningHeatRadius = 1.1f;

    // Жар атмосферного огня по состояниям 1–3.
    private static readonly float[] FireStateHeat = [0.5f, 0.75f, 1f];

    private const float BurningHeat = 0.8f;

    // Движок копирует каждую отрисовку на стек, поэтому пачки держим небольшими.
    private const int MaxHeatVertices = 4096;

    private ShaderInstance _heatBlobShader = default!;
    private EntityQuery<GasTileOverlayComponent> _gasOverlayQuery;
    private List<Entity<MapGridComponent>> _heatGrids = [];

    // Отдельный список на каждый уровень жара: у одной отрисовки один цвет.
    private readonly List<Vector2>[] _heatSpots = new List<Vector2>[FireStateHeat.Length + 1];
    private readonly List<DrawVertexUV2D> _heatVertices = new();
    private readonly List<ushort> _heatIndices = new();

    private void InitializeHeat()
    {
        _heatBlobShader = _proto.Index(HeatBlobShader).Instance();
        _gasOverlayQuery = _entMan.GetEntityQuery<GasTileOverlayComponent>();
        for (var i = 0; i < _heatSpots.Length; i++)
        {
            _heatSpots[i] = new List<Vector2>();
        }
    }

    /// <summary>
    /// Рисует жар от огня и горящих сущностей в мягкую маску. Возвращает null, если в обзоре ничего не горит.
    /// </summary>
    private Texture? DrawHeat(in OverlayDrawArgs args)
    {
        var area = args.WorldAABB.Enlarged(FireHeatRadius);
        if (!CollectHeatSpots(args.MapId, args.WorldBounds, area))
            return null;

        var viewport = args.Viewport;
        var size = ScaledSize(viewport, HeatScale);

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Heat?.Size != size)
        {
            res.Heat?.Dispose();
            res.Heat = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                SmoothSampling,
                name: "sunrise-heat-haze");
        }

        var matrix = res.Heat.GetWorldToLocalMatrix(viewport.Eye!, viewport.RenderScale * (size / (Vector2) viewport.Size));
        var handle = args.WorldHandle;

        handle.RenderInRenderTarget(res.Heat,
            () =>
            {
                handle.UseShader(_heatBlobShader);
                handle.SetTransform(matrix);
                for (var level = 0; level < _heatSpots.Length; level++)
                {
                    var burning = level >= FireStateHeat.Length;
                    var heat = burning ? BurningHeat : FireStateHeat[level];
                    var radius = burning ? BurningHeatRadius : FireHeatRadius;
                    DrawHeatSpots(handle, _heatSpots[level], radius, new Color(heat, heat, heat));
                }
            },
            Color.Black);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
        return res.Heat.Texture;
    }

    private bool CollectHeatSpots(MapId mapId, Box2Rotated worldBounds, Box2 area)
    {
        var found = false;
        foreach (var spots in _heatSpots)
        {
            spots.Clear();
        }

        if (Preview)
        {
            _heatSpots[FireStateHeat.Length].Add(PreviewHeatSource);
            return true;
        }

        _heatGrids.Clear();
        _map.FindGridsIntersecting(mapId, area, ref _heatGrids);
        foreach (var grid in _heatGrids)
        {
            if (!_gasOverlayQuery.TryComp(grid.Owner, out var overlay))
                continue;

            var (_, _, worldMatrix, invMatrix) = _xform.GetWorldPositionRotationMatrixWithInv(grid.Owner);
            var tileSize = grid.Comp.TileSize;
            var local = invMatrix.TransformBox(worldBounds).Enlarged(FireHeatRadius + tileSize);

            foreach (var chunk in overlay.Chunks.Values)
            {
                var enumerator = new GasChunkEnumerator(chunk);
                while (enumerator.MoveNext(out var gas))
                {
                    if (gas.FireState == 0)
                        continue;

                    var index = chunk.Origin + new Vector2i(enumerator.X, enumerator.Y);
                    var centre = (index + new Vector2(0.5f)) * tileSize;
                    if (!local.Contains(centre))
                        continue;

                    var level = Math.Clamp(gas.FireState - 1, 0, FireStateHeat.Length - 1);
                    _heatSpots[level].Add(Vector2.Transform(centre, worldMatrix));
                    found = true;
                }
            }
        }

        var burning = _entMan.EntityQueryEnumerator<FireVisualsComponent, TransformComponent>();
        while (burning.MoveNext(out _, out var fire, out var xform))
        {
            // Источник света огня существует только пока сущность горит.
            if (fire.LightEntity == null || xform.MapID != mapId)
                continue;

            var position = _xform.GetWorldPosition(xform);
            if (!area.Contains(position))
                continue;

            _heatSpots[FireStateHeat.Length].Add(position);
            found = true;
        }

        return found;
    }

    private void DrawHeatSpots(DrawingHandleWorld handle, List<Vector2> spots, float radius, Color heat)
    {
        foreach (var spot in spots)
        {
            if (_heatVertices.Count + 4 > MaxHeatVertices)
                FlushHeat(handle, heat);

            var start = (ushort) _heatVertices.Count;
            _heatVertices.Add(new DrawVertexUV2D(spot + new Vector2(-radius, -radius), new Vector2(0f, 0f)));
            _heatVertices.Add(new DrawVertexUV2D(spot + new Vector2(radius, -radius), new Vector2(1f, 0f)));
            _heatVertices.Add(new DrawVertexUV2D(spot + new Vector2(radius, radius), new Vector2(1f, 1f)));
            _heatVertices.Add(new DrawVertexUV2D(spot + new Vector2(-radius, radius), new Vector2(0f, 1f)));
            _heatIndices.Add(start);
            _heatIndices.Add((ushort) (start + 1));
            _heatIndices.Add((ushort) (start + 2));
            _heatIndices.Add(start);
            _heatIndices.Add((ushort) (start + 2));
            _heatIndices.Add((ushort) (start + 3));
        }

        FlushHeat(handle, heat);
    }

    private void FlushHeat(DrawingHandleWorld handle, Color heat)
    {
        if (_heatVertices.Count == 0)
            return;

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList,
            Texture.White,
            CollectionsMarshal.AsSpan(_heatIndices),
            CollectionsMarshal.AsSpan(_heatVertices),
            heat);

        _heatVertices.Clear();
        _heatIndices.Clear();
    }
}
