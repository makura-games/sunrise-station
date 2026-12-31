using System.Numerics;
using Content.Client.Parallax.Data; // Sunrise-Edit — слой звёздного неба.
using Content.Client.Parallax.Managers;
using Content.Shared.CCVar;
using Content.Shared.Parallax.Biomes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Parallax;

public sealed partial class ParallaxOverlay : Overlay
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    // [Dependency] private IPrototypeManager _prototypeManager = default!; // Sunrise-edit
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IParallaxManager _manager = default!;
    private readonly SharedMapSystem _mapSystem;
    private readonly ParallaxSystem _parallax;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public ParallaxOverlay()
    {
        ZIndex = ParallaxSystem.ParallaxZIndex;
        IoCManager.InjectDependencies(this);
        _mapSystem = _entManager.System<SharedMapSystem>();
        _parallax = _entManager.System<ParallaxSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace || _entManager.HasComponent<BiomeComponent>(_mapSystem.GetMapOrInvalid(args.MapId)))
            return false;

        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        if (!_configurationManager.GetCVar(CCVars.ParallaxEnabled))
            return;

        var position = args.Viewport.Eye?.Position.Position ?? Vector2.Zero;

        var layers = _parallax.GetParallaxLayers(args.MapId);
        var realTime = (float) _timing.RealTime.TotalSeconds;

        // Sunrise edit start - слои рисуются через кеш неба, плавную смену параллакса и эффекты неба.
        DrawSunriseSky(in args, layers, position, realTime);
        // Sunrise edit end
    }

    // Sunrise edit start - тело vanilla-цикла вынесено в метод, чтобы слой можно было рисовать в render target.
    private void DrawLayer(
        DrawingHandleWorld worldHandle,
        in ParallaxLayerPrepared layer,
        in SkyDrawContext context,
        int index,
        Color modulate)
    {
        var tex = layer.Texture;
        var rotation = layer.Config.Rotation;
        var position = context.EyePosition;
        var realTime = context.RealTime;

        // Полноэкранный слой не участвует в parallax-сдвиге.
        if (layer.Config.Fullscreen)
        {
            ApplyFrameParameters(layer, in context, index);
            ParallaxDrawingHelpers.DrawFullscreenLayer(worldHandle, layer, context.WorldBounds, context.ViewportSize, modulate);
            return;
        }

        // Звёздное небо рисуется одним проходом в координатах неба.
        if (layer.TextureSource is SkyParallaxTextureSource sky)
        {
            DrawSkyLayer(worldHandle, layer, sky, in context, index, modulate);
            return;
        }

        // Size of the texture in world units.
        // Процедурный слой использует логический размер вместо backing texture 1x1.
        var size = (layer.TextureSize / EyeManager.PixelsPerMeter) * layer.Config.Scale;

        // Размер процедурной звезды остаётся стабильным при изменении camera zoom.
        var renderedTextureSize = layer.TextureSize
            * layer.Config.Scale
            * context.RenderScale
            * context.EyeScale;
        ParallaxDrawingHelpers.UpdateShaderParameters(layer, renderedTextureSize);
        ApplyFrameParameters(layer, in context, index);
        using var shaderScope = ParallaxDrawingHelpers.PushShader(worldHandle, layer.Shader);

        // The "home" position is the effective origin of this layer.
        // Parallax shifting is relative to the home, and shifts away from the home and towards the Eye centre.
        // The effects of this are such that a slowness of 1 anchors the layer to the centre of the screen, while a slowness of 0 anchors the layer to the world.
        // (For values 0.0 to 1.0 this is in effect a lerp, but it's deliberately unclamped.)
        // The ParallaxAnchor adapts the parallax for station positioning and possibly map-specific tweaks.
        var home = layer.Config.WorldHomePosition + _manager.ParallaxAnchor;
        var scrolled = layer.Config.Scrolling * realTime;

        // Origin - start with the parallax shift itself.
        var originBL = (position - home) * layer.Config.Slowness + scrolled;

        // Place at the home.
        originBL += home;

        // Adjust.
        originBL += layer.Config.WorldAdjustPosition;

        // Положение объекта неба меняется от раунда к раунду.
        originBL += GetSeedJitter(layer, in context, index);

        // Небесный объект не уходит за край экрана при любом размере вида.
        originBL = ClampToView(layer, in context, originBL, size);

        // Centre the image.
        originBL -= size / 2;

        if (layer.Config.Tiled)
        {
            // Remove offset so we can floor.
            var flooredBL = context.WorldAABB.BottomLeft - originBL;

            // Floor to background size.
            flooredBL = (flooredBL / size).Floored() * size;

            // Re-offset.
            flooredBL += originBL;

            for (var x = flooredBL.X; x < context.WorldAABB.Right; x += size.X)
            {
                for (var y = flooredBL.Y; y < context.WorldAABB.Top; y += size.Y)
                {
                    ParallaxDrawingHelpers.DrawTextureRect(
                        worldHandle,
                        tex,
                        Box2.FromDimensions(new Vector2(x, y), size),
                        rotation,
                        modulate);
                }
            }
        }
        else
        {
            ParallaxDrawingHelpers.DrawTextureRect(
                worldHandle,
                tex,
                Box2.FromDimensions(originBL, size),
                rotation,
                modulate);
        }
    }
    // Sunrise edit end
}

