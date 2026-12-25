using System.Numerics;
using Content.Client.Graphics;
using Content.Client.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Полноэкранная постобработка: свечение, мягкий край поля зрения, сумеречное зрение, пылинки, блики пола, марево, эффекты урона и взрывов, цветокоррекция, яркость, виньетка и зерно.
/// Заодно готовит подсветку спрайтов и цвета поверхностей для <see cref="GlobalIlluminationOverlay"/>.
/// </summary>
public sealed partial class ScreenPostProcessOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> PostProcessShader = "SunriseScreenPostProcess";
    private static readonly ProtoId<ShaderPrototype> SourceShader = "SunriseWorldLightSource";
    private static readonly ProtoId<ShaderPrototype> BloomExtractShader = "SunriseBloomExtract";

    private const float BloomScale = 0.5f;

    // Линейная фильтрация, чтобы уменьшенные цели не давали ступенек при чтении в полном размере.
    private static readonly TextureSampleParameters SmoothSampling = new() { Filter = true };

    public const float MaxBloom = 3f;
    public const float MinBrightness = 0.8f;
    public const float MaxBrightness = 1.3f;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private ILightManager _lightManager = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    private readonly OverlayResourceCache<CachedResources> _resources = new();
    private readonly ShaderInstance _shader;
    private readonly ShaderInstance _bloomShader;
    private readonly ShaderInstance _sourceShader;
    internal readonly Overlay LightSource;
    private readonly GridStencilSystem _gridStencil;
    private readonly EntityLookupSystem _lookup;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _xform;
    private readonly SharedMapSystem _map;
    private readonly ScreenImpactSystem _impact;
    private readonly ColorGradingSystem _grading;
    private readonly EntityQuery<MapComponent> _mapQuery;
    private readonly GridStencilSystem.TileStencilPredicate _isSolidFloor;

    // Итоговые силы эффектов; 0 — эффект выключен.
    internal bool Preview { get; init; }
    internal ColorGradingSystem.Grade PreviewGrade = ColorGradingSystem.Grade.Identity;
    internal float PreviewImpact;
    internal Vector2 PreviewHeatSource;

    public float Bloom;
    public float Scotopic;
    public float Vignette;
    public float Grain;
    public float Dust;
    public float Haze;
    public float Gloss;
    public bool FloorReflections;
    public float Brightness = 1f;
    public float BloomThreshold;
    public float BloomRadius;

    // Ширина мягкого края поля зрения в тайлах; 0 — край жёсткий, как у движка.
    public float SoftFov;
    public const float MaxSoftFov = 0.25f;

    public ScreenPostProcessOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = -130;

        _shader = _proto.Index(PostProcessShader).InstanceUnique();
        _sourceShader = _proto.Index(SourceShader).InstanceUnique();
        _bloomShader = _proto.Index(BloomExtractShader).InstanceUnique();
        _gridStencil = _entMan.System<GridStencilSystem>();
        _lookup = _entMan.System<EntityLookupSystem>();
        _sprite = _entMan.System<SpriteSystem>();
        _xform = _entMan.System<SharedTransformSystem>();
        _map = _entMan.System<SharedMapSystem>();
        _impact = _entMan.System<ScreenImpactSystem>();
        _grading = _entMan.System<ColorGradingSystem>();
        _mapQuery = _entMan.GetEntityQuery<MapComponent>();
        _isSolidFloor = IsSolidFloor;

        InitializeHeat();
        InitializeWet();
        InitializeEmission();
        LightSource = new LightSourceOverlay(this);
        InitializeFov();
    }

    public bool AnyEffectEnabled =>
        Bloom > 0f || Scotopic > 0f || Vignette > 0f || Grain > 0f || Dust > 0f || Haze > 0f || Gloss > 0f || SoftFov > 0f ||
        MathF.Abs(Brightness - 1f) > 0.001f;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || args.MapId == MapId.Nullspace)
            return false;

        if (Preview)
            return AnyEffectEnabled || EmissionWanted || MainEyeEffectsWanted;

        _impact.UpdateWaves(args.MapId);
        return AnyEffectEnabled || _impact.HasWaves || IsMainEye(args) && (EmissionWanted || MainEyeEffectsWanted);
    }

    private bool MainEyeEffectsWanted => Preview
        ? PreviewImpact > 0f || !PreviewGrade.IsIdentity
        : _impact.Aberration > 0f || _impact.Flash > 0f || !_grading.Current.IsIdentity;

    // Расслоение, вспышка и цветокоррекция относятся к игроку, а не к камерам на мониторах.
    private bool IsMainEye(in OverlayDrawArgs args)
    {
        return Preview || args.Viewport.Eye == _eyeManager.CurrentEye;
    }

    private bool IsLit(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye is { DrawLight: true }
               && _lightManager.Enabled
               && _lightManager.DrawLighting
               && _mapQuery.TryComp(args.MapUid, out var map)
               && map.LightingEnabled;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var eye = args.Viewport.Eye!;
        var lit = IsLit(args);
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());
        var world = res.WorldFrame == _timing.CurFrame && res.WorldMap == args.MapId ? res.World?.Texture : null;

        // Без карты света нельзя понять, что светится.
        var bloom = lit ? Bloom : 0f;
        Texture? strip = null;
        var wetTexture = lit && Gloss > 0f ? DrawWet(args, out strip) : null;
        var stripScale = strip == null ? 0f : args.Viewport.Size.Y / (float) strip.Height;
        var bloomScale = 1f;
        var bloomTexture = world != null && lit && (bloom > 0f || Gloss > 0f)
            ? DrawBloom(args, world, strip, stripScale, out bloomScale)
            : null;
        var heatTexture = Haze > 0f ? DrawHeat(args) : null;

        var mainEye = IsMainEye(args);
        // Отражённый свет считается только для глаза игрока.
        if (lit && mainEye && EmissionWanted)
            DrawEmission(args, world);

        if (!AnyEffectEnabled && !_impact.HasWaves && !(mainEye && MainEyeEffectsWanted))
        {
            DrawEmissionDebug(args);
            return;
        }

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("WORLD_TEXTURE", world ?? ScreenTexture);
        _shader.SetParameter("LIGHT_TEXTURE", args.Viewport.LightRenderTarget.Texture);
        _shader.SetParameter("BLOOM_TEXTURE", bloomTexture ?? ScreenTexture);
        _shader.SetParameter("HEAT_TEXTURE", heatTexture ?? ScreenTexture);
        _shader.SetParameter("WET_TEXTURE", wetTexture ?? ScreenTexture);
        _shader.SetParameter("haze", heatTexture != null ? Haze : 0f);
        _shader.SetParameter("gloss", wetTexture != null ? Gloss : 0f);
        _shader.SetParameter("glossGlow", bloomTexture != null ? 1f : 0f);
        _shader.SetParameter("REFLECTION_STRIP", strip ?? ScreenTexture);
        _shader.SetParameter("stripScale", stripScale);
        _shader.SetParameter("wetScale", strip == null ? 1f : args.Viewport.Size.Y / (float) (args.Viewport.Size.Y + strip.Height));
        _shader.SetParameter("bloomScale", bloomScale);
        _shader.SetParameter("lightAvailable", lit ? 1f : 0f);
        _shader.SetParameter("scotopic", Scotopic);
        _shader.SetParameter("bloom", bloomTexture != null ? bloom : 0f);
        _shader.SetParameter("vignette", Vignette);
        _shader.SetParameter("brightness", Math.Clamp(Brightness, MinBrightness, MaxBrightness));
        _shader.SetParameter("grain", Grain);
        _shader.SetParameter("dust", lit ? Dust : 0f);

        _shader.SetParameter("aberration", Preview ? PreviewImpact : mainEye ? _impact.Aberration : 0f);
        _shader.SetParameter("flash", !Preview && mainEye ? _impact.Flash : 0f);
        _shader.SetParameter("flashColor", _impact.FlashColor);

        var grade = Preview ? PreviewGrade : mainEye ? _grading.Current : ColorGradingSystem.Grade.Identity;
        _shader.SetParameter("gradeTint", grade.Tint);
        _shader.SetParameter("gradeShadows", grade.Shadows);
        _shader.SetParameter("gradeSaturation", grade.Saturation);
        _shader.SetParameter("gradeContrast", grade.Contrast);
        _shader.SetParameter("wave0", Preview ? Vector4.Zero : _impact.Waves[0]);
        _shader.SetParameter("wave1", Preview ? Vector4.Zero : _impact.Waves[1]);
        _shader.SetParameter("wave2", Preview ? Vector4.Zero : _impact.Waves[2]);
        _shader.SetParameter("wave3", Preview ? Vector4.Zero : _impact.Waves[3]);

        args.WorldBounds.GetCorners(out var bottomLeft, out var bottomRight, out _, out var topLeft);
        _shader.SetParameter("worldOrigin", bottomLeft);
        _shader.SetParameter("worldAxisX", bottomRight - bottomLeft);
        _shader.SetParameter("worldAxisY", topLeft - bottomLeft);

        var fov = lit && eye.DrawFov && _lightManager.DrawHardFov;
        var softFov = fov ? Math.Clamp(SoftFov, 0f, MaxSoftFov) : 0f;
        _shader.SetParameter("FOV_TEXTURE", args.Viewport.FovRenderTarget.Texture);
        _shader.SetParameter("WALL_TEXTURE", softFov > 0f ? DrawWallMask(args) : ScreenTexture);
        _shader.SetParameter("fovEnabled", fov ? 1f : 0f);
        _shader.SetParameter("softFov", softFov);
        _shader.SetParameter("eyePosition", eye.Position.Position);

        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);

        DrawEmissionDebug(args);
    }

    private Texture DrawBloom(in OverlayDrawArgs args, Texture world, Texture? strip, float stripScale, out float bloomScale)
    {
        var viewport = args.Viewport;
        var screenSize = ScaledSize(viewport, BloomScale);
        // Для бликов ламп нужны 12 шагов по 0,12 тайла и небольшой запас для размытия.
        var padding = strip == null ? 0 : (int) MathF.Ceiling(strip.Height * (ReflectionGlowTiles / ReflectionSourceTiles) * BloomScale);
        var size = screenSize + new Vector2i(0, padding);
        bloomScale = screenSize.Y / (float) size.Y;

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Bloom?.Size != size)
        {
            res.DisposeBloom();
            var format = new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb);
            res.Bloom = _clyde.CreateRenderTarget(size, format, SmoothSampling, name: "sunrise-bloom");
            res.BloomBlur = _clyde.CreateRenderTarget(size, format, SmoothSampling, name: "sunrise-bloom-blur");
        }

        var target = res.Bloom;
        var handle = args.WorldHandle;
        var solid = _gridStencil.GetTileStencil(args, "sunrise-solid-floor", "sunrise-solid-floor-stencil", _isSolidFloor);

        _bloomShader.SetParameter("SCREEN_TEXTURE", world);
        _bloomShader.SetParameter("LIGHT_TEXTURE", viewport.LightRenderTarget.Texture);
        _bloomShader.SetParameter("STENCIL_TEXTURE", solid.Texture);
        _bloomShader.SetParameter("REFLECTION_STRIP", strip ?? world);
        _bloomShader.SetParameter("stripScale", stripScale);
        _bloomShader.SetParameter("targetSize", (Vector2) screenSize);
        _bloomShader.SetParameter("threshold", Math.Clamp(BloomThreshold, 0f, 1f));

        handle.RenderInRenderTarget(target,
            () =>
            {
                handle.UseShader(_bloomShader);
                handle.SetTransform(Matrix3x2.Identity);
                handle.DrawRect(Box2.FromDimensions(Vector2.Zero, size), Color.White);
            },
            Color.Black);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);

        _clyde.BlurRenderTarget(viewport, target, res.BloomBlur!, viewport.Eye!, MathF.Max(0f, BloomRadius));
        return target.Texture;
    }

    private bool IsSolidFloor(Entity<MapGridComponent> grid, TileRef tile)
    {
        if (tile.Tile.IsEmpty)
            return false;

        return _tileDefs[tile.Tile.TypeId] is ContentTileDefinition { MapAtmosphere: false, ShowsSpace: false };
    }

    private static Vector2i ScaledSize(IClydeViewport viewport, float scale)
    {
        return new Vector2i(
            Math.Max(1, (int) MathF.Ceiling(viewport.Size.X * scale)),
            Math.Max(1, (int) MathF.Ceiling(viewport.Size.Y * scale)));
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();
        _shader.Dispose();
        _bloomShader.Dispose();
        _sourceShader.Dispose();
        _reflectionSourceShader.Dispose();
        _occludedReflectionShader.Dispose();
        LightSource.Dispose();
        DisposeEmission();
        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? World;
        public uint WorldFrame;
        public MapId WorldMap;
        public IRenderTexture? Bloom;
        public IRenderTexture? BloomBlur;
        public IRenderTexture? Heat;
        public IRenderTexture? Wet;
        public IRenderTexture? ReflectionStrip;
        public IRenderTexture? Walls;
        public IRenderTexture? SpritePixels;
        public IRenderTexture? SpriteWalls;
        public IRenderTexture? Sources;
        public IRenderTexture? SpriteLight;
        public Vector4 SourceUv;
        public uint SpriteFrame;
        public IRenderTexture? Albedo;
        public bool HasAlbedo;

        // Размеры, для которых не удалось создать float-цель, чтобы не пытаться каждый кадр.
        public Vector2i? FailedEmissionSize;
        public Vector2i? FailedAlbedoSize;

        // Маска тайлов станции последнего прохода; принадлежит GridStencilSystem, здесь только для отладки.
        public IRenderTexture? Stencil;
        public uint EmissionFrame;
        public Box2Rotated EmissionBounds;
        public MapId EmissionMap;

        public void Dispose()
        {
            World?.Dispose();
            World = null;
            DisposeBloom();
            Heat?.Dispose();
            Heat = null;
            Wet?.Dispose();
            Wet = null;
            ReflectionStrip?.Dispose();
            ReflectionStrip = null;
            Walls?.Dispose();
            Walls = null;
            DisposeSpriteTargets();
            Albedo?.Dispose();
            Albedo = null;
            HasAlbedo = false;
            Stencil = null;
        }

        public void DisposeSpriteTargets()
        {
            SpritePixels?.Dispose();
            SpriteWalls?.Dispose();
            Sources?.Dispose();
            SpriteLight?.Dispose();
            SpritePixels = SpriteWalls = Sources = SpriteLight = null;
            SpriteFrame = 0;
        }

        public void DisposeBloom()
        {
            Bloom?.Dispose();
            BloomBlur?.Dispose();
            Bloom = null;
            BloomBlur = null;
        }
    }
}
