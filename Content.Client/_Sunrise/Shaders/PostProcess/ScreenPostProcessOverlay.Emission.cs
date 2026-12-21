using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Shaders.PostProcess;

// Захват светящихся пикселей и цветов поверхностей для GlobalIlluminationOverlay.
public sealed partial class ScreenPostProcessOverlay
{
    private static readonly ProtoId<ShaderPrototype> EmissionExtractShader = "SunriseGiEmissionExtract";
    private static readonly ProtoId<ShaderPrototype> AlbedoExtractShader = "SunriseGiAlbedoExtract";
    private static readonly ProtoId<ShaderPrototype> ClearShader = "SunriseGiClear";
    private static readonly ProtoId<ShaderPrototype> DebugCopyShader = "SunriseGiCopy";

    private const float EmissionScale = 0.25f;

    private static readonly Color StarlightColor = Color.FromSrgb(Color.FromHex("#9db8ff"));

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ILogManager _log = default!;

    private ShaderInstance _emissionShader = default!;
    private ShaderInstance _albedoShader = default!;
    private ShaderInstance _clearShader = default!;
    private ShaderInstance _debugCopyShader = default!;
    private EntityQuery<TransformComponent> _xformQuery;
    private GridStencilSystem.TileStencilPredicate _isStationTile = default!;

    private readonly HashSet<Entity<SpriteComponent>> _movingSprites = new();
    private readonly List<Box2Rotated> _movingSpriteBounds = new();

    public bool GiEnabled;
    public bool GiEmission;
    public bool GiStarlight;
    public bool GiSurfaceColor;
    public float GiEmissionStrength;
    public float GiEmissionThreshold;
    public float GiStarlightStrength;
    public int GiDebug;

    private void InitializeEmission()
    {
        _emissionShader = _proto.Index(EmissionExtractShader).InstanceUnique();
        _albedoShader = _proto.Index(AlbedoExtractShader).InstanceUnique();
        _clearShader = _proto.Index(ClearShader).InstanceUnique();
        _debugCopyShader = _proto.Index(DebugCopyShader).InstanceUnique();
        _xformQuery = _entMan.GetEntityQuery<TransformComponent>();
        _isStationTile = IsStationTile;
    }

    private bool EmissionWanted => GiEnabled && (GiEmission || GiStarlight || GiSurfaceColor);

    internal Vector3 Starlight => GiStarlight
        ? new Vector3(StarlightColor.R, StarlightColor.G, StarlightColor.B) * MathF.Max(0f, GiStarlightStrength)
        : Vector3.Zero;

    internal IRenderTexture GetStationStencil(in OverlayDrawArgs args)
    {
        return _gridStencil.GetTileStencil(args, "sunrise-gi-station", "sunrise-gi-station-stencil", _isStationTile);
    }

    /// <summary>
    /// Светящиеся пиксели прошлого кадра этого вьюпорта и, если включено, цвета поверхностей.
    /// </summary>
    /// <param name="bounds">Мировая область текстур, чтобы перенести их в следующий кадр.</param>
    public bool TryGetEmission(IClydeViewport viewport,
        MapId map,
        [NotNullWhen(true)] out Texture? texture,
        out Texture? albedo,
        out Box2Rotated bounds)
    {
        texture = null;
        albedo = null;
        bounds = default;

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Emission == null || res.EmissionFrame != _timing.CurFrame - 1 || res.EmissionMap != map)
            return false;

        texture = res.Emission.Texture;
        albedo = res.HasAlbedo ? res.Albedo?.Texture : null;
        bounds = res.EmissionBounds;
        return true;
    }

    private void DrawEmission(in OverlayDrawArgs args)
    {
        var viewport = args.Viewport;
        var size = ScaledSize(viewport, EmissionScale);
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());

        // Луч останавливается на первой светящейся точке. Интерполяция с чёрным затемняла её при движении.
        if (!TryEnsureTarget(ref res.Emission, ref res.FailedEmissionSize, size, "sunrise-gi-emission", default))
            return;

        var target = res.Emission!;
        var handle = args.WorldHandle;
        var matrix = target.GetWorldToLocalMatrix(viewport.Eye!, viewport.RenderScale * (size / (Vector2) viewport.Size));
        var bounds = args.WorldBounds.Enlarged(1f);
        var stencil = GetStationStencil(args);

        _emissionShader.SetParameter("SCREEN_TEXTURE", ScreenTexture!);
        _emissionShader.SetParameter("LIGHT_TEXTURE", viewport.LightRenderTarget.Texture);
        _emissionShader.SetParameter("STENCIL_TEXTURE", stencil.Texture);
        _emissionShader.SetParameter("targetSize", (Vector2) size);
        _emissionShader.SetParameter("threshold", Math.Clamp(GiEmissionThreshold, 0f, 1f));
        _emissionShader.SetParameter("emissionStrength", GiEmission ? MathF.Max(0f, GiEmissionStrength) : 0f);

        _clearShader.SetParameter("STENCIL_TEXTURE", stencil.Texture);
        _clearShader.SetParameter("targetSize", (Vector2) size);

        CollectMovingSprites(args);

        handle.RenderInRenderTarget(target,
            () =>
            {
                handle.UseShader(_emissionShader);
                handle.SetTransform(matrix);
                handle.DrawRect(bounds, Color.White);
                CutMovingSprites(handle);
            },
            Color.Black);

        res.HasAlbedo = GiSurfaceColor && DrawAlbedo(res, size, matrix, bounds, handle, viewport, stencil);
        _movingSpriteBounds.Clear();

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);

        res.Stencil = stencil;
        res.EmissionFrame = _timing.CurFrame;
        res.EmissionBounds = args.WorldBounds;
        res.EmissionMap = args.MapId;
    }

    private bool DrawAlbedo(CachedResources res,
        Vector2i size,
        Matrix3x2 matrix,
        Box2Rotated bounds,
        DrawingHandleWorld handle,
        IClydeViewport viewport,
        IRenderTexture stencil)
    {
        if (!TryEnsureTarget(ref res.Albedo, ref res.FailedAlbedoSize, size, "sunrise-gi-albedo", SmoothSampling))
            return false;

        _albedoShader.SetParameter("SCREEN_TEXTURE", ScreenTexture!);
        _albedoShader.SetParameter("LIGHT_TEXTURE", viewport.LightRenderTarget.Texture);
        _albedoShader.SetParameter("STENCIL_TEXTURE", stencil.Texture);
        _albedoShader.SetParameter("targetSize", (Vector2) size);

        handle.RenderInRenderTarget(res.Albedo!,
            () =>
            {
                handle.UseShader(_albedoShader);
                handle.SetTransform(matrix);
                handle.DrawRect(bounds, Color.White);
                CutMovingSprites(handle);
            },
            Color.Transparent);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
        return true;
    }

    private bool TryEnsureTarget(ref IRenderTexture? target,
        ref Vector2i? failedSize,
        Vector2i size,
        string name,
        TextureSampleParameters sampling)
    {
        if (target?.Size == size)
            return true;

        if (failedSize == size)
            return false;

        target?.Dispose();
        target = null;
        try
        {
            target = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba16F),
                sampling,
                name: name);
            return true;
        }
        catch (Exception e)
        {
            // Без float-целей отражённый свет тоже не работает.
            failedSize = size;
            _log.GetSawmill("light").Warning($"Global illumination capture disabled, can't create a float render target: {e.Message}");
            return false;
        }
    }

    // В отражённый свет попадает только закреплённое: движущееся оставляло бы шлейф в накопленном свете.
    private void CollectMovingSprites(in OverlayDrawArgs args)
    {
        _movingSprites.Clear();
        _movingSpriteBounds.Clear();
        _lookup.GetEntitiesIntersecting(args.MapId,
            args.WorldAABB,
            _movingSprites,
            LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);

        var eyeRotation = args.Viewport.Eye!.Rotation;
        foreach (var sprite in _movingSprites)
        {
            // Закреплённое без физики (кабели, настенные лампы) тоже попадает в выборку, но не двигается.
            if (!sprite.Comp.Visible || !_xformQuery.TryComp(sprite, out var xform) || xform.Anchored)
                continue;

            var (position, rotation) = _xform.GetWorldPositionRotation(xform);
            var spriteBounds = _sprite.CalculateBounds(sprite, position, rotation, eyeRotation);
            _movingSpriteBounds.Add(spriteBounds);
        }

        _movingSprites.Clear();
    }

    private void CutMovingSprites(DrawingHandleWorld handle)
    {
        handle.UseShader(_clearShader);
        foreach (var box in _movingSpriteBounds)
        {
            handle.DrawRect(box, Color.Transparent);
        }
    }

    /// <summary>
    /// Показывает поверх экрана светящиеся пиксели (отладка 3), цвета поверхностей (4) или маску тайлов станции (5).
    /// </summary>
    private void DrawEmissionDebug(in OverlayDrawArgs args)
    {
        if (GiDebug is not (3 or 4 or 5))
            return;

        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());
        if (res.EmissionFrame != _timing.CurFrame)
            return;

        var texture = GiDebug switch
        {
            3 => res.Emission,
            4 => res.HasAlbedo ? res.Albedo : null,
            _ => res.Stencil,
        };

        if (texture == null)
            return;

        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        _debugCopyShader.SetParameter("STENCIL_TEXTURE", res.Stencil!.Texture);
        _debugCopyShader.SetParameter("starlight", GiDebug == 3 ? Starlight : Vector3.Zero);
        handle.UseShader(_debugCopyShader);
        handle.DrawTextureRect(texture.Texture, args.WorldBounds);
        handle.UseShader(null);
    }

    // Решётка считается станцией, чтобы мостки над ней освещались звёздами вокруг; стеклянный пол — открытым космосом.
    private bool IsStationTile(Entity<MapGridComponent> grid, TileRef tile)
    {
        if (tile.Tile.IsEmpty)
            return false;

        return _tileDefs[tile.Tile.TypeId] is not ContentTileDefinition { ShowsSpace: true };
    }

    private void DisposeEmission()
    {
        _emissionShader.Dispose();
        _albedoShader.Dispose();
        _clearShader.Dispose();
        _debugCopyShader.Dispose();
    }
}
