using Content.Client._Sunrise.Parallax;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым vanilla-оверлеем.
namespace Content.Client.Parallax;

/// <summary>
/// Часть оверлея, которая поверх неба карты рисует эффекты неба:
/// тонировку космоса и дополнительные слои с весом эффекта. Эффекты не кешируются, потому что быстро меняются.
/// </summary>
public sealed partial class ParallaxOverlay
{
    [Dependency] private IPrototypeManager _prototype = default!;

    private static readonly ProtoId<ShaderPrototype> TintShader = "unshaded";

    private SkyEffectSystem? _skyEffect;
    private ShaderInstance? _tintShader;

    /// <param name="args">Аргументы отрисовки оверлея.</param>
    /// <param name="context">Параметры кадра.</param>
    /// <param name="visibility">Множитель видимости: во время смены параллакса эффекты новой карты проявляются вместе с ней.</param>
    private void DrawSkyEffects(in OverlayDrawArgs args, in SkyDrawContext context, float visibility)
    {
        // Конструктор оверлея vanilla, поэтому систему получаем лениво.
        _skyEffect ??= _entManager.System<SkyEffectSystem>();

        var mapUid = _mapSystem.GetMapOrInvalid(args.MapId);

        // Направление на солнце в координатах экрана: X вправо, Y вниз, как у UV полноэкранного слоя.
        var sunDirection = System.Numerics.Vector2.Zero;
        if (_skyEffect.TryGetSunDirection(mapUid, out var worldSun))
        {
            var local = System.Numerics.Vector2.TransformNormal(worldSun, args.Viewport.GetWorldToLocalMatrix());
            if (local.LengthSquared() > 0.000001f)
                sunDirection = System.Numerics.Vector2.Normalize(local);
        }

        var effects = _skyEffect.GetActiveEffects(mapUid);
        for (var i = 0; i < effects.Count; i++)
        {
            var active = effects[i];
            var weight = active.Weight * visibility;
            if (weight <= 0f)
                continue;

            // Тонировка идёт первой, чтобы не гасить собственные слои эффекта.
            if (active.Effect.TintStrength > 0f)
                DrawTint(in args, active.Effect.Tint.WithAlpha(Math.Clamp(active.Effect.TintStrength * weight, 0f, 1f)));

            if (active.Effect.Parallax is not { } parallax)
                continue;

            var layers = _manager.GetParallaxLayers(parallax);
            ApplyEffectParameters(layers, in active, context.RoundSeed, sunDirection);
            DrawLayers(args.WorldHandle, layers, in context, Color.White.WithAlpha(weight));
        }
    }

    /// <summary>
    /// Передаёт шейдерам эффекта возраст, длительность и seed конкретного запуска.
    /// Так сверхновая знает свою фазу, комета — свою траекторию, а солнечная вспышка — сторону солнца.
    /// </summary>
    private static void ApplyEffectParameters(
        ParallaxLayerPrepared[] layers,
        in SkyEffectSystem.ActiveSkyEffect active,
        int roundSeed,
        System.Numerics.Vector2 sunDirection)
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

    private void DrawTint(in OverlayDrawArgs args, Color color)
    {
        _tintShader ??= _prototype.Index(TintShader).Instance();

        using var shaderScope = ParallaxDrawingHelpers.PushShader(args.WorldHandle, _tintShader);
        args.WorldHandle.DrawRect(args.WorldBounds, color);
    }
}
