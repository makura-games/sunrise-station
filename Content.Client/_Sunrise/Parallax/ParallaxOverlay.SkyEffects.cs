using System.Numerics;
using Content.Client._Sunrise.Parallax;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым vanilla-оверлеем.
namespace Content.Client.Parallax;

/// <summary>
/// Эффекты между слоями карты входят в кеш неба. Остальные рисуются поверх готового неба.
/// </summary>
public sealed partial class ParallaxOverlay
{
    [Dependency] private IPrototypeManager _prototype = default!;

    private static readonly ProtoId<ShaderPrototype> TintShader = "unshaded";

    private SkyEffectSystem? _skyEffect;
    private ShaderInstance? _tintShader;

    private static Vector2 GetSunDirection(in OverlayDrawArgs args, SkyEffectSystem system, EntityUid mapUid)
    {
        if (!system.TryGetSunDirection(mapUid, out var worldSun))
            return Vector2.Zero;

        // В экранных координатах X направлен вправо, Y вниз, как у UV полноэкранного слоя.
        var local = Vector2.TransformNormal(worldSun, args.Viewport.GetWorldToLocalMatrix());
        return local.LengthSquared() > 0.000001f ? Vector2.Normalize(local) : Vector2.Zero;
    }

    private void DrawSkyEffect(DrawingHandleWorld handle, in SkyDrawContext context, int orderIndex)
    {
        var active = context.Effects[context.Order.Effects[orderIndex].SourceIndex];
        var weight = active.Weight * context.Transition;
        if (weight <= 0f)
            return;

        // Тонировка идёт первой, чтобы не гасить собственные слои эффекта.
        if (active.Effect.TintStrength > 0f)
        {
            var alpha = Math.Clamp(active.Effect.TintStrength * weight, 0f, 1f);
            DrawTint(handle, context.WorldBounds, active.Effect.Tint.WithAlpha(alpha));
        }

        if (active.Effect.Parallax is not { } parallax)
            return;

        var layers = _manager.GetParallaxLayers(parallax);
        ApplyEffectParameters(layers, in active, context.RoundSeed, context.SunDirection);
        DrawLayers(handle, layers, in context, Color.White.WithAlpha(weight));
    }

    /// <summary>
    /// Передаёт шейдерам эффекта возраст, длительность и seed конкретного запуска.
    /// Так сверхновая знает свою фазу, комета — свою траекторию, а солнечная вспышка — сторону солнца.
    /// </summary>
    private static void ApplyEffectParameters(
        ParallaxLayerPrepared[] layers,
        in SkyEffectSystem.ActiveSkyEffect active,
        int roundSeed,
        Vector2 sunDirection)
    {
        var seed = (float) ((active.Id * 977 + roundSeed * 131) % 4096);
        foreach (var layer in layers)
        {
            if (layer.Shader == null)
                continue;

            layer.Shader.SetParameter("effectTime", active.Elapsed);
            layer.Shader.SetParameter("effectDuration", active.Duration);
            layer.Shader.SetParameter("effectSeed", seed);
            layer.Shader.SetParameter("sunDirection", sunDirection);
        }
    }

    private void DrawTint(DrawingHandleWorld handle, in Box2Rotated bounds, Color color)
    {
        _tintShader ??= _prototype.Index(TintShader).Instance();

        using var shaderScope = ParallaxDrawingHelpers.PushShader(handle, _tintShader);
        handle.DrawRect(bounds, color);
    }
}
