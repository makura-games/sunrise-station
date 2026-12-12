using System.Numerics;
using Content.Client.Parallax.Data;
using Robust.Client.Graphics;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax;

/// <summary>
/// Contains shared drawing operations for world and UI parallax renderers.
/// </summary>
internal static class ParallaxDrawingHelpers
{
    /// <summary>
    /// Updates parameters whose values depend on the rendered size of a procedural layer.
    /// </summary>
    public static void UpdateShaderParameters(in ParallaxLayerPrepared layer, Vector2 renderedSize)
    {
        if (layer.Shader == null || layer.TextureSource is not ProceduralParallaxTextureSource)
            return;

        var safeSize = Vector2.Max(renderedSize, Vector2.One);
        layer.Shader.SetParameter("uvPixelSpan", Vector2.One / safeSize);
    }

    /// <summary>
    /// Длительность плавного проявления слоя после загрузки, в секундах.
    /// </summary>
    public const float FadeInSeconds = 0.8f;

    /// <summary>
    /// Цвет модуляции, который плавно проявляет слой после загрузки вместо резкого появления.
    /// </summary>
    public static Color GetFadeModulate(in ParallaxLayerPrepared layer, float realTime)
    {
        var progress = Math.Clamp((realTime - layer.LoadedAt) / FadeInSeconds, 0f, 1f);
        return Color.White.WithAlpha(progress * progress * (3f - 2f * progress));
    }

    /// <summary>
    /// Applies a shader and restores the previous drawing state when the returned scope is disposed.
    /// </summary>
    public static ShaderScope PushShader(DrawingHandleBase handle, ShaderInstance? shader)
    {
        return new ShaderScope(handle, shader);
    }

    public static void DrawTextureRect(
        DrawingHandleWorld handle,
        Texture texture,
        Box2 bounds,
        Angle rotation,
        Color? modulate = null)
    {
        if (rotation == Angle.Zero)
        {
            handle.DrawTextureRect(texture, bounds, modulate);
            return;
        }

        var rotatedBounds = new Box2Rotated(bounds, rotation, bounds.Center);
        handle.DrawTextureRect(texture, in rotatedBounds, modulate);
    }

    // Буфер вершин квада неба. Отрисовка идёт только из главного потока.
    private static readonly DrawVertexUV2DColor[] SkyVertices = new DrawVertexUV2DColor[6];

    // В UI нет линз и гиперпространства, но массивы uniforms должны быть полного размера.
    private static readonly Vector2[] NoLensOffsets = new Vector2[4];
    private static readonly float[] NoLensRadii = new float[4];

    /// <summary>
    /// Рисует квад, в UV2 вершин которого лежат координаты неба в метрах.
    /// Шейдер неба получает их интерполяцией без зависимости от ориентации UV квада.
    /// </summary>
    public static void DrawSkyQuad(
        DrawingHandleBase handle,
        Texture texture,
        Vector2 bottomLeft,
        Vector2 bottomRight,
        Vector2 topRight,
        Vector2 topLeft,
        Vector2 skyBottomLeft,
        Vector2 skyBottomRight,
        Vector2 skyTopRight,
        Vector2 skyTopLeft,
        Color modulate)
    {
        var color = Color.FromSrgb(modulate);
        SetSkyVertex(0, bottomLeft, new Vector2(0f, 1f), skyBottomLeft, color);
        SetSkyVertex(1, bottomRight, new Vector2(1f, 1f), skyBottomRight, color);
        SetSkyVertex(2, topRight, new Vector2(1f, 0f), skyTopRight, color);
        SetSkyVertex(3, bottomLeft, new Vector2(0f, 1f), skyBottomLeft, color);
        SetSkyVertex(4, topRight, new Vector2(1f, 0f), skyTopRight, color);
        SetSkyVertex(5, topLeft, new Vector2(0f, 0f), skyTopLeft, color);

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, texture, SkyVertices);
    }

    /// <summary>
    /// Рисует слой звёздного неба в UI-рендере. Возвращает <see langword="false"/>, если слой не звёздное небо.
    /// </summary>
    /// <param name="handle">Экранный handle контрола.</param>
    /// <param name="layer">Слой параллакса.</param>
    /// <param name="pixelSize">Размер контрола в пикселях.</param>
    /// <param name="pixelsPerMeter">Масштаб неба: пикселей на метр.</param>
    /// <param name="offset">Смещение прокрутки контрола в пикселях.</param>
    /// <param name="realTime">Реальное время в секундах.</param>
    /// <param name="modulate">Модуляция цвета.</param>
    public static bool TryDrawScreenSky(
        DrawingHandleScreen handle,
        in ParallaxLayerPrepared layer,
        Vector2 pixelSize,
        float pixelsPerMeter,
        Vector2 offset,
        float realTime,
        Color modulate)
    {
        if (layer.TextureSource is not SkyParallaxTextureSource sky)
            return false;

        if (layer.Shader == null || sky.PlaneCount == 0)
            return true;

        // Экранная ось Y направлена вниз, а ось неба — вверх.
        var safePixelsPerMeter = MathF.Max(pixelsPerMeter, 0.001f);
        var camera = new Vector2(offset.X, -offset.Y) / safePixelsPerMeter;
        sky.ApplyPlaneShifts(layer.Shader, camera, realTime, layer.Config.Slowness, screenSpace: true, safePixelsPerMeter, SkyWarp.None);
        sky.ApplyFrameParameters(layer.Shader, 0, 0f);
        sky.ApplyModifiers(layer.Shader, NoLensOffsets, NoLensRadii, 0, SkyWarp.None, Color.White.WithAlpha(0f));

        var half = pixelSize / 2f / safePixelsPerMeter;
        using var shaderScope = PushShader(handle, layer.Shader);
        DrawSkyQuad(
            handle,
            layer.Texture,
            new Vector2(0f, pixelSize.Y),
            pixelSize,
            new Vector2(pixelSize.X, 0f),
            Vector2.Zero,
            new Vector2(-half.X, -half.Y),
            new Vector2(half.X, -half.Y),
            new Vector2(half.X, half.Y),
            new Vector2(-half.X, half.Y),
            modulate);
        return true;
    }

    private static void SetSkyVertex(int index, Vector2 position, Vector2 uv, Vector2 skyPosition, Color color)
    {
        SkyVertices[index] = new DrawVertexUV2DColor(position, uv, color)
        {
            UV2 = skyPosition,
        };
    }

    /// <summary>
    /// Рисует полноэкранный слой по повёрнутым границам viewport, чтобы UV совпадали с экраном.
    /// </summary>
    public static void DrawFullscreenLayer(
        DrawingHandleWorld handle,
        in ParallaxLayerPrepared layer,
        in Box2Rotated worldBounds,
        Vector2 viewportSize,
        Color? modulate = null)
    {
        UpdateShaderParameters(layer, viewportSize);
        using var shaderScope = PushShader(handle, layer.Shader);
        handle.DrawTextureRect(layer.Texture, in worldBounds, modulate);
    }

    public static void DrawTextureRect(
        DrawingHandleScreen handle,
        Texture texture,
        UIBox2 bounds,
        Angle rotation,
        Color? modulate = null)
    {
        if (rotation == Angle.Zero)
        {
            handle.DrawTextureRect(texture, bounds, modulate);
            return;
        }

        var oldTransform = handle.GetTransform();
        var center = bounds.Center;
        var rotationTransform =
            Matrix3x2.CreateTranslation(-center) *
            Matrix3Helpers.CreateRotation(rotation.Theta) *
            Matrix3x2.CreateTranslation(center);

        handle.SetTransform(rotationTransform * oldTransform);
        try
        {
            handle.DrawTextureRect(texture, bounds, modulate);
        }
        finally
        {
            handle.SetTransform(oldTransform);
        }
    }

    // Не ref struct: sandbox ILVerify запрещает методы, возвращающие ref struct.
    public readonly struct ShaderScope : IDisposable
    {
        private readonly DrawingHandleBase _handle;
        private readonly ShaderInstance? _previousShader;

        public ShaderScope(DrawingHandleBase handle, ShaderInstance? shader)
        {
            _handle = handle;
            _previousShader = handle.GetShader();
            handle.UseShader(shader);
        }

        public void Dispose()
        {
            _handle.UseShader(_previousShader);
        }
    }
}
