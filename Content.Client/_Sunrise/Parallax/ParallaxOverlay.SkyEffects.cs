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

    private void DrawSkyEffects(in OverlayDrawArgs args, in SkyDrawContext context)
    {
        // Конструктор оверлея vanilla, поэтому систему получаем лениво.
        _skyEffect ??= _entManager.System<SkyEffectSystem>();

        var effects = _skyEffect.GetActiveEffects(_mapSystem.GetMapOrInvalid(args.MapId));
        for (var i = 0; i < effects.Count; i++)
        {
            var (effect, weight) = effects[i];

            // Тонировка идёт первой, чтобы не гасить собственные слои эффекта.
            if (effect.TintStrength > 0f)
                DrawTint(in args, effect.Tint.WithAlpha(Math.Clamp(effect.TintStrength * weight, 0f, 1f)));

            if (effect.Parallax is { } parallax)
                DrawLayers(args.WorldHandle, _manager.GetParallaxLayers(parallax), in context, Color.White.WithAlpha(weight));
        }
    }

    private void DrawTint(in OverlayDrawArgs args, Color color)
    {
        _tintShader ??= _prototype.Index(TintShader).Instance();

        using var shaderScope = ParallaxDrawingHelpers.PushShader(args.WorldHandle, _tintShader);
        args.WorldHandle.DrawRect(args.WorldBounds, color);
    }
}
