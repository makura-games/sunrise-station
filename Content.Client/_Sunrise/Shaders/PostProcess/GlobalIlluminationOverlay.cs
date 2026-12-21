using System.Numerics;
using Content.Client.Graphics;
using Content.Client.Overlays;
using Content.Client._Sunrise.ThermalVision;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Добавляет в карту света один отскок света от стен до тонмаппинга.
/// </summary>
/// <remarks>
/// По мотивам 2D GI Сэма Бигоса (https://github.com/samuelbigos/godot_2d_global_illumination, MIT).
/// Jump flood строит поле расстояний до стен, затем лучи от пикселей пола собирают свет ближайших стен.
/// Результат копится между кадрами через перепроекцию и поворот лучей, поэтому свет со временем уходит дальше.
/// Итог размывается и добавляется в карту света.
/// Работает только для глаза игрока и до <see cref="LightTonemapOverlay"/>, чтобы отражённый свет тоже сжимался.
/// </remarks>
public sealed partial class GlobalIlluminationOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> SeedShader = "SunriseGiSeed";
    private static readonly ProtoId<ShaderPrototype> JumpFloodShader = "SunriseGiJumpFlood";
    private static readonly ProtoId<ShaderPrototype> TraceShader = "SunriseGiTrace";
    private static readonly ProtoId<ShaderPrototype> CompositeShader = "SunriseGiComposite";
    private static readonly ProtoId<ShaderPrototype> DebugShader = "SunriseGiDebug";
    private static readonly ProtoId<ShaderPrototype> CopyShader = "SunriseGiCopy";
    private static readonly ProtoId<ShaderPrototype> CopyByPixelShader = "SunriseLightTonemapCopy";
    private static readonly ProtoId<ShaderPrototype> EmissionSeedShader = "SunriseGiEmissionSeed";

    // Доля отражённого света прошлого кадра, которую сохраняет пиксель. Больше — глаже, но медленнее реакция.
    private const float HistoryWeight = 0.85f;

    // Предел обратной связи, чтобы повторные отскоки всегда сходились.
    private const float MaxFeedback = 0.8f;

    private const int FrameCycle = 64;

    public const float MinResolution = 0.25f;
    public const float MaxResolution = 1f;
    public const int MinRays = 4;
    public const int MaxRays = 32;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private ILightManager _lightManager = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    private readonly OverlayResourceCache<CachedResources> _resources = new();
    private readonly OccluderPolygonBatch _occluders;
    private readonly EntityQuery<MapComponent> _mapQuery;

    private readonly ShaderInstance _seedShader;
    private readonly ShaderInstance _jumpFloodShader;
    private readonly ShaderInstance _traceShader;
    private readonly ShaderInstance _compositeShader;
    private readonly ShaderInstance _debugShader;
    private readonly ShaderInstance _copyShader;
    private readonly ShaderInstance _copyByPixelShader;
    private readonly ShaderInstance _emissionSeedShader;

    private int _frame;

    // Ставится, если нельзя создать float-цель.
    private bool _unsupported;

    public bool Enabled;
    public float Resolution = 0.5f;
    public bool Temporal;
    public float Distance;
    public int Rays = 8;
    public float Strength;
    public float Blur;
    public int Debug;
    public bool Emission;
    public bool Starlight;
    public bool SurfaceColor;
    public float SurfaceTint;
    public float FloorBounce;

    public GlobalIlluminationOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = -151;

        _occluders = new OccluderPolygonBatch(_entMan);
        _mapQuery = _entMan.GetEntityQuery<MapComponent>();

        _seedShader = _proto.Index(SeedShader).InstanceUnique();
        _jumpFloodShader = _proto.Index(JumpFloodShader).InstanceUnique();
        _traceShader = _proto.Index(TraceShader).InstanceUnique();
        _compositeShader = _proto.Index(CompositeShader).InstanceUnique();
        _debugShader = _proto.Index(DebugShader).InstanceUnique();
        _copyShader = _proto.Index(CopyShader).InstanceUnique();
        _copyByPixelShader = _proto.Index(CopyByPixelShader).InstanceUnique();
        _emissionSeedShader = _proto.Index(EmissionSeedShader).InstanceUnique();
    }

    // Приборы ночного и теплового зрения сами подменяют освещение, отражённый свет им только мешает.
    private bool VisionOverlayActive()
    {
        return _overlayManager.HasOverlay<NightVisionOverlay>() || _overlayManager.HasOverlay<ThermalVisionOverlay>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var eye = args.Viewport.Eye;
        if (!Enabled
            || _unsupported
            || eye == null
            || eye != _eyeManager.CurrentEye
            || !eye.DrawLight
            || !_lightManager.Enabled
            || !_lightManager.DrawLighting
            || VisionOverlayActive())
            return false;

        return _mapQuery.TryComp(args.MapUid, out var map) && map.LightingEnabled;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var viewport = args.Viewport;
        var eye = viewport.Eye!;
        var light = viewport.LightRenderTarget;
        var resolution = Math.Clamp(Resolution, MinResolution, MaxResolution);
        var size = new Vector2i(
            Math.Max(1, (int) MathF.Ceiling(light.Size.X * resolution)),
            Math.Max(1, (int) MathF.Ceiling(light.Size.Y * resolution)));

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.SeedA?.Size != size && !TryCreateTargets(res, size))
            return;

        var handle = args.WorldHandle;
        var sizeF = (Vector2) size;
        var giMatrix = res.SeedA!.GetWorldToLocalMatrix(eye, viewport.RenderScale * (sizeF / viewport.Size));
        var giBounds = args.WorldBounds.Enlarged(1f);
        var strength = MathF.Max(0f, Strength);
        var historyValid = Temporal && res.HistoryValid && res.HistoryMap == args.MapId;

        // Тайлы в пиксели цели с учётом зума и поворота глаза.
        var pixelsPerTile = (Vector2.Transform(Vector2.UnitX, giMatrix) - Vector2.Transform(Vector2.Zero, giMatrix)).Length();
        var maxDistance = MathF.Max(1f, Distance * pixelsPerTile);

        // 1. Светящиеся спрайты и цвета поверхностей прошлого кадра.
        var emission = res.Emission!;
        Texture? emissionSource = null;
        Texture? albedoSource = null;
        var emissionBounds = default(Box2Rotated);
        ScreenPostProcessOverlay? post = null;
        var hasEmission = (Emission || Starlight || SurfaceColor)
                          && _overlayManager.TryGetOverlay(out post)
                          && post.TryGetEmission(viewport, args.MapId, out emissionSource, out albedoSource, out emissionBounds);

        // Граница стекла известна уже в этом кадре. Переносить её вместе со спрайтами не нужно.
        var stencil = hasEmission && Starlight ? post!.GetStationStencil(args).Texture : null;
        Reproject(handle, emission, emissionSource, emissionBounds, giMatrix, Color.Black,
            stencil, stencil != null ? post!.Starlight : Vector3.Zero);

        var albedo = res.Albedo!;
        var hasAlbedo = hasEmission && albedoSource != null;
        Reproject(handle, albedo, hasAlbedo ? albedoSource : null, emissionBounds, giMatrix, Color.Transparent);

        // 2. Семена: окклюдеры и светящиеся пиксели.
        var mapId = args.MapId;
        var queryBounds = args.WorldAABB.Enlarged(1f);
        handle.RenderInRenderTarget(res.SeedA,
            () =>
            {
                handle.UseShader(_seedShader);
                _occluders.Draw(handle, mapId, queryBounds, giMatrix);

                if (hasEmission)
                {
                    _emissionSeedShader.SetParameter("targetSize", sizeF);
                    handle.UseShader(_emissionSeedShader);
                    handle.SetTransform(giMatrix);
                    handle.DrawTextureRect(emission.Texture, giBounds);
                }
            },
            Color.Transparent);

        // 3. Jump flood от первой степени двойки за дальностью луча до одного пикселя.
        var step = 1;
        while (step < maxDistance && step < Math.Max(sizeF.X, sizeF.Y))
            step <<= 1;

        _jumpFloodShader.SetParameter("targetSize", sizeF);
        var source = res.SeedA!;
        var dest = res.SeedB!;
        for (; step >= 1; step >>= 1)
        {
            _jumpFloodShader.SetParameter("stepSize", (float) step);
            var input = source;
            handle.RenderInRenderTarget(dest,
                () =>
                {
                    handle.UseShader(_jumpFloodShader);
                    handle.SetTransform(giMatrix);
                    handle.DrawTextureRect(input.Texture, giBounds);
                },
                Color.Transparent);

            (source, dest) = (dest, source);
        }

        var sdf = source;

        // 4. Отражённый свет прошлого кадра в пикселях этого. Новые области остаются прозрачными и считаются заново.
        var history = res.History!;
        Reproject(handle, history, historyValid ? res.Accumulated!.Texture : null, res.HistoryBounds, giMatrix, Color.Transparent);

        // 5. Трассировка с подмешиванием истории.
        _traceShader.SetParameter("LIGHT_TEXTURE", light.Texture);
        _traceShader.SetParameter("targetSize", sizeF);
        _traceShader.SetParameter("maxDistance", maxDistance);
        _traceShader.SetParameter("rays", Math.Clamp(Rays, MinRays, MaxRays));
        _traceShader.SetParameter("HISTORY_TEXTURE", history.Texture);
        _traceShader.SetParameter("EMISSION_TEXTURE", emission.Texture);
        _traceShader.SetParameter("ALBEDO_TEXTURE", albedo.Texture);
        _traceShader.SetParameter("surfaceTint", hasAlbedo ? Math.Clamp(SurfaceTint, 0f, 1f) : 0f);
        _traceShader.SetParameter("floorBounce", hasAlbedo ? MathF.Max(0f, FloorBounce) : 0f);
        _traceShader.SetParameter("emissionGain", hasEmission ? 1f / MathF.Max(strength, 0.01f) : 0f);
        _traceShader.SetParameter("historyWeight", Temporal ? HistoryWeight : 0f);
        // Свет, который стена получила от отражений, она тоже отбрасывает, каждый кадр чуть больше.
        _traceShader.SetParameter("feedback", Temporal ? MathF.Min(strength, MaxFeedback) : 0f);
        // Лучи немного поворачиваются каждый кадр, история их усредняет.
        _frame = (_frame + 1) % FrameCycle;
        _traceShader.SetParameter("frame", Temporal ? (float) _frame : 0f);

        var accumulated = res.Accumulated!;
        handle.RenderInRenderTarget(accumulated,
            () =>
            {
                handle.UseShader(_traceShader);
                handle.SetTransform(giMatrix);
                handle.DrawTextureRect(sdf.Texture, giBounds);
            },
            Color.Black);

        res.HistoryValid = Temporal;
        res.HistoryBounds = args.WorldBounds;
        res.HistoryMap = args.MapId;

        // 6. Размывается копия: сама история должна оставаться чёткой, иначе она расплывается с каждым кадром.
        var bounce = res.Bounce!;
        _copyByPixelShader.SetParameter("targetSize", sizeF);
        handle.RenderInRenderTarget(bounce,
            () =>
            {
                handle.UseShader(_copyByPixelShader);
                handle.SetTransform(giMatrix);
                handle.DrawTextureRect(accumulated.Texture, giBounds);
            },
            Color.Black);

        // 7. Добавление в карту света.
        var lightMatrix = light.GetWorldToLocalMatrix(eye, viewport.RenderScale * (light.Size / (Vector2) viewport.Size));
        ShaderInstance shader;
        if (Debug is 1 or 2)
        {
            shader = _debugShader;
            shader.SetParameter("SDF_TEXTURE", sdf.Texture);
            shader.SetParameter("giSize", sizeF);
            shader.SetParameter("maxDistance", maxDistance);
            shader.SetParameter("mode", Debug);
        }
        else
        {
            shader = _compositeShader;
            giBounds.GetCorners(out var bottomLeft, out var bottomRight, out _, out var topLeft);
            var eyePosition = eye.Position.Position;
            shader.SetParameter("FOV_TEXTURE", viewport.FovRenderTarget.Texture);
            shader.SetParameter("fovEnabled", eye.DrawFov ? 1f : 0f);
            shader.SetParameter("fovOrigin", bottomLeft - eyePosition);
            shader.SetParameter("fovAxisX", bottomRight - bottomLeft);
            shader.SetParameter("fovAxisY", topLeft - bottomLeft);
        }

        shader.SetParameter("targetSize", (Vector2) light.Size);
        shader.SetParameter("strength", strength);

        handle.RenderInRenderTarget(light,
            () =>
            {
                // В режиме совместимости Clyde выбирает преобразование sRGB по активной цели.
                // Размываем линейный буфер GI после привязки линейной карты света.
                if (Blur > 0f)
                    _clyde.BlurRenderTarget(viewport, bounce, res.BlurBuffer!, eye, Blur);

                handle.UseShader(shader);
                handle.SetTransform(lightMatrix);
                handle.DrawTextureRect(bounce.Texture, giBounds);
            },
            null);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    // Переносит текстуру прошлого кадра в пиксели этого; без источника цель просто очищается.
    private void Reproject(DrawingHandleWorld handle,
        IRenderTexture target,
        Texture? source,
        Box2Rotated sourceBounds,
        Matrix3x2 matrix,
        Color clear,
        Texture? stencil = null,
        Vector3 starlight = default)
    {
        if (source == null)
        {
            handle.RenderInRenderTarget(target, () => { }, clear);
            return;
        }

        _copyShader.SetParameter("STENCIL_TEXTURE", stencil ?? source);
        _copyShader.SetParameter("starlight", starlight);
        handle.RenderInRenderTarget(target,
            () =>
            {
                handle.UseShader(_copyShader);
                handle.SetTransform(matrix);
                handle.DrawTextureRect(source, sourceBounds);
            },
            clear);
    }

    private bool TryCreateTargets(CachedResources res, Vector2i size)
    {
        res.Dispose();

        try
        {
            // Семена хранят координаты пикселей: half float не держит центры пикселей дальше 1024, поэтому полный float.
            var seedFormat = new RenderTargetFormatParameters(RenderTargetColorFormat.RG32F);
            var format = new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba16F);
            var smooth = new TextureSampleParameters { Filter = true };
            res.SeedA = _clyde.CreateRenderTarget(size, seedFormat, name: "sunrise-gi-seed-a");
            res.SeedB = _clyde.CreateRenderTarget(size, seedFormat, name: "sunrise-gi-seed-b");
            res.History = _clyde.CreateRenderTarget(size, format, name: "sunrise-gi-history");
            res.Bounce = _clyde.CreateRenderTarget(size, format, smooth, name: "sunrise-gi-bounce");
            // При переносе истории камера может сдвинуться на долю пикселя карты света.
            res.Accumulated = _clyde.CreateRenderTarget(size, format, smooth, name: "sunrise-gi-accumulated");
            res.Emission = _clyde.CreateRenderTarget(size, format, smooth, name: "sunrise-gi-emission-reprojected");
            res.Albedo = _clyde.CreateRenderTarget(size, format, smooth, name: "sunrise-gi-albedo-reprojected");
            res.BlurBuffer = _clyde.CreateRenderTarget(size, format, smooth, name: "sunrise-gi-bounce-blur");
            return true;
        }
        catch (Exception e)
        {
            res.Dispose();
            _unsupported = true;
            _log.GetSawmill("light").Warning($"Global illumination disabled, can't create a float render target: {e.Message}");
            return false;
        }
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();
        _seedShader.Dispose();
        _jumpFloodShader.Dispose();
        _traceShader.Dispose();
        _compositeShader.Dispose();
        _debugShader.Dispose();
        _copyShader.Dispose();
        _copyByPixelShader.Dispose();
        _emissionSeedShader.Dispose();
        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? SeedA;
        public IRenderTexture? SeedB;
        public IRenderTexture? Bounce;
        public IRenderTexture? BlurBuffer;

        // Неразмытый отражённый свет прошлого кадра, в который подмешивается следующий.
        public IRenderTexture? Accumulated;

        // Accumulated, перенесённый в обзор этого кадра.
        public IRenderTexture? History;

        // Светящиеся спрайты и цвета поверхностей прошлого кадра в пикселях этого.
        public IRenderTexture? Emission;
        public IRenderTexture? Albedo;

        public bool HistoryValid;
        public Box2Rotated HistoryBounds;
        public MapId HistoryMap;

        public void Dispose()
        {
            SeedA?.Dispose();
            SeedB?.Dispose();
            Bounce?.Dispose();
            BlurBuffer?.Dispose();
            Accumulated?.Dispose();
            History?.Dispose();
            Emission?.Dispose();
            Albedo?.Dispose();
            SeedA = SeedB = Bounce = BlurBuffer = Accumulated = History = Emission = Albedo = null;
            HistoryValid = false;
        }
    }
}
