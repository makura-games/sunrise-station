using System.Numerics;
using Content.Client._Sunrise.Parallax;
using Content.Client.Graphics;
using Content.Client.Parallax.Data;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым vanilla-оверлеем.
namespace Content.Client.Parallax;

/// <summary>
/// Часть оверлея, которая управляет отрисовкой неба целиком: кеширует слои карты в render target,
/// плавно сменяет параллакс при переходе между картами, рисует звёздное небо и применяет вариации seed раунда.
/// </summary>
public sealed partial class ParallaxOverlay
{
    [Dependency] private IClyde _clyde = default!;

    // Смена параллакса, например при прыжке в FTL, растягивается на это время.
    private const float TransitionSeconds = 1.5f;

    // Сдвиг слоя, после которого кеш перерисовывается. Меньший сдвиг глазу незаметен.
    private const float CacheShiftThresholdPixels = 0.35f;

    // За это время звёзды вытягиваются в полосы после входа в гиперпространство.
    private const float WarpRampSeconds = 4f;

    // Во столько раз звезда вытянута при полном растяжении.
    private const float MaxWarpStretch = 48f;

    // Столько гравитационных линз одновременно поддерживает шейдер неба.
    private const int MaxLenses = 4;

    private readonly OverlayResourceCache<SkyViewportState> _skyStates = new();

    // Модификаторы неба текущего кадра: линзы в мировых координатах, растяжение и перекраска звёзд.
    private readonly Vector2[] _lensCenters = new Vector2[MaxLenses];
    private readonly Vector2[] _lensOffsets = new Vector2[MaxLenses];
    private readonly float[] _lensRadii = new float[MaxLenses];
    private int _lensCount;
    private SkyWarp _warp = SkyWarp.None;
    private Color _starTint;
    private ShaderInstance? _blitShader;

    protected override void DisposeBehavior()
    {
        _skyStates.Dispose();
        base.DisposeBehavior();
    }

    private void DrawSunriseSky(in OverlayDrawArgs args, ParallaxLayerPrepared[] layers, Vector2 position, float realTime)
    {
        var mapUid = _mapSystem.GetMapOrInvalid(args.MapId);
        var key = new SkyKey(_parallax.GetParallax(mapUid), _parallax.GetParallaxSeed(mapUid));
        var state = _skyStates.GetForViewport(args.Viewport, static _ => new SkyViewportState());
        var transition = UpdateTransition(state, key, realTime);
        _skyEffect ??= _entManager.System<SkyEffectSystem>();
        var effects = _skyEffect.GetActiveEffects(mapUid);
        if (state.Order.Update(layers, effects))
            state.HasRender = false;

        var context = new SkyDrawContext(
            args.WorldAABB,
            args.WorldBounds,
            (Vector2) args.Viewport.Size,
            args.Viewport.RenderScale,
            args.Viewport.Eye?.Scale ?? Vector2.One,
            position,
            GetPixelsPerMeter(in args),
            realTime,
            key.Seed,
            effects,
            state.Order,
            transition,
            GetSunDirection(in args, _skyEffect, mapUid));

        CollectSkyModifiers(state, args.MapId, layers, in context);

        if (!TryDrawCachedLayers(in args, state, key, layers, in context))
            DrawLayers(args.WorldHandle, layers, in context, Color.White, state.Order.OverlayStart);

        // Прошлый параллакс гаснет поверх нового, это и есть плавная смена.
        if (transition < 1f && state.Previous is { } previous)
        {
            var previousContext = context with { RoundSeed = previous.Seed };
            var fade = 1f - transition * transition * (3f - 2f * transition);
            DrawLayers(
                args.WorldHandle,
                _manager.GetParallaxLayers(previous.Parallax),
                in previousContext,
                Color.White.WithAlpha(fade));
        }

        for (var i = state.Order.OverlayStart; i < state.Order.Effects.Count; i++)
            DrawSkyEffect(args.WorldHandle, in context, i);
    }

    /// <summary>
    /// Собирает модификаторы неба кадра: гравитационные линзы чёрных дыр, растяжение звёзд
    /// в гиперпространстве и перекраску звёзд эффектами. Они применяются прямо в шейдере неба.
    /// </summary>
    private void CollectSkyModifiers(
        SkyViewportState state,
        MapId mapId,
        ParallaxLayerPrepared[] layers,
        in SkyDrawContext context)
    {
        _lensCount = 0;

        // Чёрные дыры неба искривляют звёзды вокруг своего центра.
        for (var i = 0; i < layers.Length && _lensCount < MaxLenses; i++)
        {
            var layer = layers[i];
            if (layer.TextureSource is not BlackHoleParallaxTextureSource { Lensing: > 0f } blackHole || layer.Config.Tiled)
                continue;

            var halfWorldSize = layer.TextureSize.X * layer.Config.Scale.X / EyeManager.PixelsPerMeter * 0.5f;
            AddLens(GetLayerCenter(in layer, in context, layer.SourceIndex), blackHole.Lensing * halfWorldSize);
        }

        // Ось полёта — скорость грида под камерой, то есть самого шаттла.
        // Движение глаза не годится: шаги игрока внутри шаттла поворачивали бы полосы.
        if (_mapSystem.TryFindGridAt(mapId, context.EyePosition, out var gridUid, out _) &&
            _entManager.TryGetComponent<PhysicsComponent>(gridUid, out var gridPhysics) &&
            gridPhysics.LinearVelocity.LengthSquared() > 1f)
        {
            state.TravelDirection = Vector2.Normalize(gridPhysics.LinearVelocity);
        }

        var warp = 0f;
        var tint = Color.White;
        var tintStrength = 0f;
        var effects = context.Effects;
        for (var i = 0; i < effects.Count; i++)
        {
            var active = effects[i];
            var weight = active.Weight;

            // Звёзды вытягиваются постепенно: и после входа на карту гиперпространства, и после запуска эффекта.
            var age = MathF.Min(context.RealTime - state.TransitionStart, active.Elapsed);
            var ramp = Math.Clamp(age / WarpRampSeconds, 0f, 1f);
            ramp = ramp * ramp * (3f - 2f * ramp);
            warp = MathF.Max(warp, active.Effect.Warp * weight * ramp);

            var strength = active.Effect.StarTintStrength * weight * context.Transition;
            if (strength > tintStrength)
            {
                tintStrength = strength;
                tint = active.Effect.StarTint;
            }
        }

        _starTint = tint.WithAlpha(Math.Clamp(tintStrength, 0f, 1f));

        var stretch = MathF.Pow(MaxWarpStretch, Math.Clamp(warp, 0f, 1f));

        // Якорь лежит впереди по курсу за краем экрана, поэтому при растяжении все звёзды уходят назад.
        var anchor = context.WorldBounds.Box.Height * 0.75f;
        _warp = stretch > 1.001f ? new SkyWarp(stretch, state.TravelDirection, anchor) : SkyWarp.None;
    }

    private void AddLens(Vector2 worldCenter, float radius)
    {
        _lensCenters[_lensCount] = worldCenter;
        _lensRadii[_lensCount] = radius;
        _lensCount++;
    }

    /// <summary>
    /// Центр нетайлового слоя в мире, по той же формуле, что и в <see cref="DrawLayer"/>.
    /// </summary>
    private Vector2 GetLayerCenter(in ParallaxLayerPrepared layer, in SkyDrawContext context, int index)
    {
        var home = layer.Config.WorldHomePosition + _manager.ParallaxAnchor;
        var center = (context.EyePosition - home) * layer.Config.Slowness
            + layer.Config.Scrolling * context.RealTime
            + home
            + layer.Config.WorldAdjustPosition
            + GetSeedJitter(in layer, in context, index);

        var size = layer.TextureSize / EyeManager.PixelsPerMeter * layer.Config.Scale;
        return ClampToView(in layer, in context, center, size);
    }

    /// <summary>
    /// Удерживает центр небесного объекта в пределах вида при обычном зуме.
    /// Позиции объектов заданы в метрах от центра экрана, а размер вида у игроков разный.
    /// </summary>
    private static Vector2 ClampToView(in ParallaxLayerPrepared layer, in SkyDrawContext context, Vector2 center, Vector2 size)
    {
        if (layer.Config.Tiled || layer.TextureSource is not ProceduralParallaxTextureSource { KeepInView: true })
            return center;

        // Вид при зуме 1: от приближения и отдаления объект по экрану не ездит.
        var bounds = context.WorldBounds;
        var halfView = bounds.Box.Size * context.EyeScale / 2f;

        // Объект может выступать за край не больше чем на пятую часть своего размера.
        var limit = Vector2.Max(halfView - size * 0.3f, Vector2.Zero);

        // Ограничение считается в осях экрана, поэтому верно и при повёрнутой камере.
        var local = (-bounds.Rotation).RotateVec(center - context.EyePosition);
        local = Vector2.Clamp(local, -limit, limit);
        return context.EyePosition + bounds.Rotation.RotateVec(local);
    }

    private void DrawLayers(
        DrawingHandleWorld worldHandle,
        ParallaxLayerPrepared[] layers,
        in SkyDrawContext context,
        Color modulate,
        int effectCount = 0)
    {
        var next = 0;
        for (var i = 0; i < layers.Length; i++)
        {
            while (next < effectCount && context.Order.Effects[next].BeforeLayer == i)
                DrawSkyEffect(worldHandle, in context, next++);

            var fade = ParallaxDrawingHelpers.GetFadeModulate(layers[i], context.RealTime).A;
            DrawLayer(worldHandle, layers[i], in context, layers[i].SourceIndex, modulate.WithAlpha(modulate.A * fade));
        }
    }

    private void DrawSkyLayer(
        DrawingHandleWorld worldHandle,
        in ParallaxLayerPrepared layer,
        SkyParallaxTextureSource sky,
        in SkyDrawContext context,
        int index,
        Color modulate)
    {
        if (layer.Shader == null || sky.PlaneCount == 0)
            return;

        var home = layer.Config.WorldHomePosition + _manager.ParallaxAnchor;
        sky.ApplyPlaneShifts(
            layer.Shader,
            context.EyePosition - home,
            context.RealTime,
            layer.Config.Slowness,
            screenSpace: false,
            context.PixelsPerMeter,
            in _warp);
        ApplyFrameParameters(layer, in context, index);

        for (var i = 0; i < _lensCount; i++)
        {
            _lensOffsets[i] = _lensCenters[i] - context.EyePosition;
        }

        sky.ApplyModifiers(layer.Shader, _lensOffsets, _lensRadii, _lensCount, in _warp, _starTint);

        // В UV2 вершин лежит смещение от глаза в метрах: так небо верно при любом повороте камеры.
        var bounds = context.WorldBounds;
        var eye = context.EyePosition;
        using var shaderScope = ParallaxDrawingHelpers.PushShader(worldHandle, layer.Shader);
        ParallaxDrawingHelpers.DrawSkyQuad(
            worldHandle,
            layer.Texture,
            bounds.BottomLeft,
            bounds.BottomRight,
            bounds.TopRight,
            bounds.TopLeft,
            bounds.BottomLeft - eye,
            bounds.BottomRight - eye,
            bounds.TopRight - eye,
            bounds.TopLeft - eye,
            modulate);
    }

    /// <summary>
    /// Передаёт процедурному слою seed раунда и сдвиг оттенка.
    /// </summary>
    private static void ApplyFrameParameters(in ParallaxLayerPrepared layer, in SkyDrawContext context, int index)
    {
        if (layer.TextureSource is not ProceduralParallaxTextureSource procedural || layer.Shader == null)
            return;

        var hueShift = 0f;
        if (context.RoundSeed != 0 && layer.Config.HueJitter > 0f)
        {
            var jitter = SeedHash01(context.RoundSeed, index, 1) * 2f - 1f;
            hueShift = MathHelper.DegreesToRadians(jitter * layer.Config.HueJitter);
        }

        procedural.ApplyFrameParameters(layer.Shader, context.RoundSeed, hueShift);
    }

    /// <summary>
    /// Смещение нетайлового слоя по seed раунда в пределах <see cref="ParallaxLayerConfig.SeedJitter"/>.
    /// </summary>
    private static Vector2 GetSeedJitter(in ParallaxLayerPrepared layer, in SkyDrawContext context, int index)
    {
        var range = layer.Config.SeedJitter;
        if (context.RoundSeed == 0 || layer.Config.Tiled || range == Vector2.Zero)
            return Vector2.Zero;

        return new Vector2(
            (SeedHash01(context.RoundSeed, index, 2) * 2f - 1f) * range.X,
            (SeedHash01(context.RoundSeed, index, 3) * 2f - 1f) * range.Y);
    }

    private bool TryDrawCachedLayers(
        in OverlayDrawArgs args,
        SkyViewportState state,
        SkyKey key,
        ParallaxLayerPrepared[] layers,
        in SkyDrawContext context)
    {
        if (layers.Length == 0 || !_configurationManager.GetCVar(SunriseCCVars.ParallaxSkyCache))
        {
            state.Dispose();
            return false;
        }

        var targetSize = args.Viewport.RenderTarget.Size;
        var target = state.Target;
        if (target == null || target.Size != targetSize)
        {
            state.Dispose();
            target = _clyde.CreateRenderTarget(
                targetSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: nameof(ParallaxOverlay));
            state.Target = target;
        }

        var rotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        if (NeedsRedraw(state, key, layers, in context, rotation))
        {
            var worldHandle = args.WorldHandle;
            var worldToLocal = args.Viewport.GetWorldToLocalMatrix();
            var renderContext = context;

            // Небо за параллаксом всегда чёрное, поэтому кеш непрозрачен и выводится без двойного смешивания альфы.
            worldHandle.RenderInRenderTarget(target, () =>
            {
                worldHandle.SetTransform(worldToLocal);
                DrawLayers(worldHandle, layers, in renderContext, Color.White, state.Order.OverlayStart);
                worldHandle.SetTransform(Matrix3x2.Identity);
            }, Color.Black);

            state.HasRender = true;
            state.RenderKey = key;
            state.EyePosition = context.EyePosition;
            state.EyeRotation = rotation;
            state.EyeScale = context.EyeScale;
            state.RenderScale = context.RenderScale;
            state.Anchor = _manager.ParallaxAnchor;
            state.RenderTime = context.RealTime;
            state.StarTint = _starTint;
        }

        _blitShader ??= _prototype.Index(TintShader).Instance();
        using var shaderScope = ParallaxDrawingHelpers.PushShader(args.WorldHandle, _blitShader);
        args.WorldHandle.DrawTextureRect(target.Texture, args.WorldBounds);
        return true;
    }

    private bool NeedsRedraw(
        SkyViewportState state,
        SkyKey key,
        ParallaxLayerPrepared[] layers,
        in SkyDrawContext context,
        Angle rotation)
    {
        if (!state.HasRender ||
            state.RenderKey != key ||
            state.EyeRotation != rotation ||
            state.EyeScale != context.EyeScale ||
            state.RenderScale != context.RenderScale ||
            state.Anchor != _manager.ParallaxAnchor)
        {
            return true;
        }

        // Полосы гиперпространства текут каждый кадр, а перекраска звёзд меняется, пока эффект проявляется.
        if (_warp.Stretch > 1.001f || state.StarTint != _starTint)
            return true;

        var elapsed = MathF.Max(context.RealTime - state.RenderTime, 0f);
        var eyeDistance = (context.EyePosition - state.EyePosition).Length();
        var animated = state.Order.OverlayStart > 0;

        foreach (var layer in layers)
        {
            // Пока слой проявляется после загрузки, кеш обновляется каждый кадр.
            if (context.RealTime - layer.LoadedAt < ParallaxDrawingHelpers.FadeInSeconds)
                return true;

            if (layer.TextureSource is ProceduralParallaxTextureSource)
                animated = true;

            if (layer.Config.Fullscreen)
                continue;

            // Оценка сверху сдвига слоя на экране с последней перерисовки.
            float shift;
            if (layer.TextureSource is SkyParallaxTextureSource sky)
            {
                var factor = sky.GetMaxParallaxFactor(layer.Config.Slowness, out var scrolling);
                shift = eyeDistance * factor + scrolling.Length() * elapsed;
            }
            else
            {
                shift = eyeDistance * MathF.Abs(1f - layer.Config.Slowness) + layer.Config.Scrolling.Length() * elapsed;
            }

            if (shift * context.PixelsPerMeter > CacheShiftThresholdPixels)
                return true;
        }

        var fps = Math.Max(_configurationManager.GetCVar(SunriseCCVars.ParallaxSkyCacheFps), 1);
        return animated && elapsed >= 1f / fps;
    }

    private static float UpdateTransition(SkyViewportState state, SkyKey key, float realTime)
    {
        if (state.Current is not { } current)
        {
            state.Current = key;
            return 1f;
        }

        if (current != key)
        {
            state.Previous = current;
            state.Current = key;
            state.TransitionStart = realTime;
        }

        if (state.Previous == null)
            return 1f;

        var progress = Math.Clamp((realTime - state.TransitionStart) / TransitionSeconds, 0f, 1f);
        if (progress >= 1f)
            state.Previous = null;

        return progress;
    }

    private static float GetPixelsPerMeter(in OverlayDrawArgs args)
    {
        var worldHeight = args.WorldBounds.Box.Height;
        return worldHeight > 0f ? args.Viewport.Size.Y / worldHeight : EyeManager.PixelsPerMeter;
    }

    /// <summary>
    /// Детерминированное число от 0 до 1 для seed раунда, слоя и назначения.
    /// </summary>
    private static float SeedHash01(int seed, int index, int salt)
    {
        unchecked
        {
            var hash = 2166136261u;
            hash = (hash ^ (uint) seed) * 16777619u;
            hash = (hash ^ (uint) index) * 16777619u;
            hash = (hash ^ (uint) salt) * 16777619u;
            hash ^= hash >> 15;
            hash *= 0x2C1B3C6Du;
            hash ^= hash >> 12;
            return (hash & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>
    /// Параметры кадра, общие для всех слоёв. Нужны отдельно от <see cref="OverlayDrawArgs"/>,
    /// потому что слои рисуются и внутри лямбды render target, куда in-параметр не захватить.
    /// </summary>
    private readonly record struct SkyDrawContext(
        Box2 WorldAABB,
        Box2Rotated WorldBounds,
        Vector2 ViewportSize,
        Vector2 RenderScale,
        Vector2 EyeScale,
        Vector2 EyePosition,
        float PixelsPerMeter,
        float RealTime,
        int RoundSeed,
        IReadOnlyList<SkyEffectSystem.ActiveSkyEffect> Effects,
        ParallaxDrawOrder Order,
        float Transition,
        Vector2 SunDirection);

    /// <summary>
    /// Параллакс и seed, которые сейчас видны в viewport.
    /// </summary>
    private readonly record struct SkyKey(string Parallax, int Seed);

    private sealed class SkyViewportState : IDisposable
    {
        public IRenderTexture? Target;
        public bool HasRender;
        public SkyKey RenderKey;
        public Vector2 EyePosition;
        public Angle EyeRotation;
        public Vector2 EyeScale;
        public Vector2 RenderScale;
        public Vector2 Anchor;
        public float RenderTime;
        public Color StarTint;
        public readonly ParallaxDrawOrder Order = new();

        // Ось движения шаттла: вдоль неё вытягиваются звёзды в гиперпространстве.
        public Vector2 TravelDirection = Vector2.UnitY;

        public SkyKey? Current;
        public SkyKey? Previous;
        public float TransitionStart;

        public void Dispose()
        {
            Target?.Dispose();
            Target = null;
            HasRender = false;
        }
    }
}
