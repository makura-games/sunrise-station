using System.Numerics;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

public sealed partial class ScreenPostProcessOverlay
{
    private static readonly ProtoId<ShaderPrototype> SpriteLightShader = "SunriseGiSpriteLight";

    private const float SpriteLightRadius = 3f;
    private const int SourcePixelsPerTile = 8;
    private const int Border = SourcePixelsPerTile * (int) SpriteLightRadius + 4;

    private SpriteTreeSystem _spriteTree = default!;
    private ShaderInstance _unshaded = default!;
    private ShaderInstance _spriteLightShader = default!;
    private readonly List<Entity<SpriteComponent, TransformComponent>> _nearbySprites = new();

    // Освещение строится до FOV по тем же активным слоям, которые рисует SpriteSystem.
    // На границе экрана оставляем место для источника и всех препятствий на пути к нему.
    internal Texture? DrawSpriteLight(in OverlayDrawArgs args,
        OccluderPolygonBatch occluders,
        Matrix3x2 giMatrix,
        Vector2 giSize,
        float pixelsPerTile,
        out Vector4 lightUv)
    {
        lightUv = Vector4.Zero;
        var enabled = GiEmission && GiEmissionStrength > 0f;
        if (!enabled && GiDebug != 3)
            return null;

        var viewport = args.Viewport;
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        var (size, matrix, uv, radius) = GetSpriteProjection(viewport.Size, giMatrix, giSize, pixelsPerTile);
        if (!EnsureSpriteTargets(res, size))
            return null;

        res.SourceUv = uv;
        res.SpriteFrame = _timing.CurFrame;

        var handle = args.WorldHandle;
        var eyeRotation = viewport.Eye!.Rotation;
        var mapId = args.MapId;
        var bounds = args.WorldAABB.Enlarged(SpriteLightRadius + 1f);
        var any = false;
        handle.RenderInRenderTarget(res.SpritePixels!,
            () =>
            {
                if (!enabled)
                    return;

                _spriteTree.QueryAabb(_nearbySprites, mapId, bounds);
                handle.UseShader(_unshaded);
                var rawMatrix = matrix * Matrix3x2.CreateScale(4f);
                foreach (var (uid, sprite, xform) in _nearbySprites)
                {
                    if (!xform.Anchored || !sprite.AddToTree || sprite.Color.A <= 0f)
                        continue;

                    for (var i = 0; _sprite.TryGetLayer((uid, sprite), i, out var layer, false); i++)
                    {
                        if (layer.ShaderPrototype != SpriteSystem.UnshadedId || !layer.Visible || layer.Blank ||
                            layer.CopyToShaderParameters != null || layer.Color.A <= 0f)
                            continue;

                        any |= DrawLightLayer(handle, sprite, xform, layer, eyeRotation, rawMatrix);
                    }
                }

                _nearbySprites.Clear();
            },
            default(Color));

        if (!any && GiDebug != 3)
            return null;

        handle.RenderInRenderTarget(res.SpriteWalls!,
            () =>
            {
                handle.UseShader(_unshaded);
                occluders.Draw(handle, mapId, bounds, matrix);
            },
            default(Color));

        _emissionShader.SetParameter("WALL_TEXTURE", res.SpriteWalls!.Texture);
        _emissionShader.SetParameter("targetSize", (Vector2) size);
        _emissionShader.SetParameter("threshold", Math.Clamp(GiEmissionThreshold, 0f, 1f));
        _emissionShader.SetParameter("emissionStrength", MathF.Max(0f, GiEmissionStrength));
        handle.RenderInRenderTarget(res.Sources!,
            () =>
            {
                handle.UseShader(_emissionShader);
                handle.SetTransform(Matrix3x2.Identity);
                handle.DrawTextureRect(res.SpritePixels!.Texture, Box2.FromDimensions(Vector2.Zero, size));
            },
            default(Color));

        _spriteLightShader.SetParameter("sourceSize", (Vector2) size);
        _spriteLightShader.SetParameter("worldOrigin", new Vector2(matrix.M31, size.Y - matrix.M32) * 0.5f);
        _spriteLightShader.SetParameter("radius", radius);
        handle.RenderInRenderTarget(res.SpriteLight!,
            () =>
            {
                handle.UseShader(_spriteLightShader);
                handle.SetTransform(Matrix3x2.Identity);
                handle.DrawTextureRect(res.Sources!.Texture, Box2.FromDimensions(Vector2.Zero, res.SpriteLight!.Size));
            },
            default(Color));

        lightUv = res.SourceUv;
        return res.SpriteLight!.Texture;
    }

    // Одна и та же проекция нужна для карты источников, окклюдеров и обратной выборки света.
    internal static (Vector2i Size, Matrix3x2 Matrix, Vector4 Uv, float Radius) GetSpriteProjection(
        Vector2i viewportSize,
        Matrix3x2 giMatrix,
        Vector2 giSize,
        float pixelsPerTile)
    {
        var size = new Vector2i((viewportSize.X + 7) / 8 * 2 + Border * 2,
            (viewportSize.Y + 7) / 8 * 2 + Border * 2);

        var scale = MathF.Min(SourcePixelsPerTile / pixelsPerTile, viewportSize.X / (4f * giSize.X));
        var extent = giSize * scale;
        var offset = ((Vector2) size - extent) * 0.5f;
        var matrix = giMatrix * Matrix3x2.CreateScale(scale);
        // Привязываем сетку к миру. Даже при движении на долю пикселя слой попадает в тот же блок 4×4.
        var center = matrix.Translation + offset;
        var snapped = new Vector2(MathF.Round(center.X * 0.5f), MathF.Round(center.Y * 0.5f)) * 2f;
        offset += snapped - center;
        matrix.Translation = snapped;
        var uvScale = extent / size;
        // Матрица мира задаёт координаты от верхнего края, а FRAGCOORD отсчитывает Y снизу.
        var uvOffset = new Vector2(offset.X, size.Y - extent.Y - offset.Y) / size;
        var uv = new Vector4(uvScale.X, uvScale.Y, uvOffset.X, uvOffset.Y);
        return (size, matrix, uv, SpriteLightRadius * pixelsPerTile * scale);
    }

    private bool DrawLightLayer(DrawingHandleWorld handle,
        SpriteComponent sprite,
        TransformComponent xform,
        SpriteComponent.Layer layer,
        Angle eyeRotation,
        Matrix3x2 worldToTexture)
    {
        var (position, rotation) = _xform.GetWorldPositionRotation(xform);
        var angle = (rotation + eyeRotation).Reduced().FlipPositive();
        var state = layer.ActualState;
        var direction = state == null
            ? RsiDirection.South
            : SpriteComponent.Layer.GetDirection(state.RsiDirections, angle);
        layer.GetLayerDrawMatrix(direction, out var layerMatrix);
        if (sprite.EnableDirectionOverride && state != null)
            direction = sprite.DirectionOverride.Convert(state.RsiDirections);

        var texture = state?.GetFrame(direction.OffsetRsiDir(layer.DirOffset), layer.AnimationFrame) ?? layer.Texture;
        if (texture == null)
            return false;

        var strategy = sprite.GranularLayersRendering ? layer.RenderingStrategy : LayerRenderingStrategy.UseSpriteStrategy;
        var drawRotation = strategy switch
        {
            LayerRenderingStrategy.NoRotation => -eyeRotation,
            LayerRenderingStrategy.SnapToCardinals => rotation - angle.RoundToCardinalAngle(),
            LayerRenderingStrategy.Default => rotation,
            _ when sprite.NoRotation => -eyeRotation,
            _ when sprite.SnapCardinals => rotation - angle.RoundToCardinalAngle(),
            _ => rotation,
        };

        var entityMatrix = Matrix3Helpers.CreateTransform(position, drawRotation);
        handle.SetTransform(layerMatrix * sprite.LocalMatrix * entityMatrix * worldToTexture);
        var size = texture.Size / (float) EyeManager.PixelsPerMeter;
        handle.DrawTextureRectRegion(texture, Box2.FromDimensions(size / -2, size), sprite.Color * layer.Color);
        return true;
    }

    private bool EnsureSpriteTargets(CachedResources res, Vector2i size)
    {
        if (res.Sources?.Size == size)
            return true;

        if (res.FailedEmissionSize == size)
            return false;

        res.DisposeSpriteTargets();
        try
        {
            var format = new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba16F);
            res.SpritePixels = _clyde.CreateRenderTarget(size * 4,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8), name: "sunrise-gi-sprite-pixels");
            res.SpriteWalls = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.R8), name: "sunrise-gi-sprite-walls");
            res.Sources = _clyde.CreateRenderTarget(size, format, SmoothSampling, name: "sunrise-gi-sources");
            res.SpriteLight = _clyde.CreateRenderTarget(size / 2, format, SmoothSampling, name: "sunrise-gi-sprite-light");
            return true;
        }
        catch (Exception e)
        {
            res.DisposeSpriteTargets();
            res.FailedEmissionSize = size;
            _log.GetSawmill("light").Warning($"Sprite lighting disabled, can't create render targets: {e.Message}");
            return false;
        }
    }
}
