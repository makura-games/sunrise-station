using System.Numerics;
using Content.Shared.Fluids.Components;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Sunrise.Shaders.PostProcess;

public sealed partial class ScreenPostProcessOverlay
{
    private static readonly ProtoId<ShaderPrototype> WetMaskShader = "SunriseWetMask";
    private static readonly ProtoId<ShaderPrototype> WetCoverShader = "SunriseWetCover";
    private static readonly ProtoId<TagPrototype> CarpetTag = "Carpet";

    private const float WetScale = 0.25f;

    private ShaderInstance _wetTileShader = default!;
    private ShaderInstance _wetSpriteShader = default!;
    private ShaderInstance _wetCoverShader = default!;
    private TagSystem _tags = default!;
    private EntityQuery<SpriteComponent> _spriteQuery;
    private EntityQuery<OccluderComponent> _occluderQuery;

    private List<Entity<MapGridComponent>> _wetGrids = [];
    private readonly HashSet<Entity<PuddleComponent>> _puddles = new();
    private readonly HashSet<Entity<SpriteComponent>> _coverCandidates = new();
    private readonly List<(Matrix3x2 Transform, int Start, int Count)> _shinyGrids = new();
    private readonly List<(Box2 Box, float Shine)> _shinyTiles = new();
    private readonly List<(Entity<SpriteComponent> Sprite, Vector2 Position, Angle Rotation)> _wetSprites = new();
    private readonly List<(Entity<SpriteComponent> Sprite, Vector2 Position, Angle Rotation)> _coverSprites = new();

    private void InitializeWet()
    {
        _tags = _entMan.System<TagSystem>();
        _spriteQuery = _entMan.GetEntityQuery<SpriteComponent>();
        _occluderQuery = _entMan.GetEntityQuery<OccluderComponent>();

        _wetCoverShader = _proto.Index(WetCoverShader).Instance();
        _wetTileShader = _proto.Index(WetMaskShader).InstanceUnique();
        _wetTileShader.SetParameter("softness", 0.02f);
        _wetTileShader.SetParameter("fromTexture", 0f);
        _wetSpriteShader = _proto.Index(WetMaskShader).InstanceUnique();
        _wetSpriteShader.SetParameter("softness", 0.02f);
        _wetSpriteShader.SetParameter("fromTexture", 1f);
    }

    private void DisposeWet()
    {
        _wetTileShader.Dispose();
        _wetSpriteShader.Dispose();
    }

    /// <summary>
    /// Рисует полированные тайлы и лужи в мягкую маску, альфа которой задаёт глянцевость пола.
    /// Возвращает null, если в обзоре нет глянцевого пола.
    /// </summary>
    private Texture? DrawWet(in OverlayDrawArgs args)
    {
        if (!CollectWet(args.MapId, args.WorldBounds, args.WorldAABB))
            return null;

        var viewport = args.Viewport;
        var size = ScaledSize(viewport, WetScale);

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Wet?.Size != size)
        {
            res.Wet?.Dispose();
            res.Wet = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                SmoothSampling,
                name: "sunrise-wet-floor");
        }

        var matrix = res.Wet.GetWorldToLocalMatrix(viewport.Eye!, viewport.RenderScale * (size / (Vector2) viewport.Size));
        var handle = args.WorldHandle;
        var eyeRotation = viewport.Eye!.Rotation;

        handle.RenderInRenderTarget(res.Wet,
            () =>
            {
                handle.UseShader(_wetTileShader);
                foreach (var (transform, start, count) in _shinyGrids)
                {
                    handle.SetTransform(Matrix3x2.Multiply(transform, matrix));
                    for (var i = start; i < start + count; i++)
                    {
                        var (box, shine) = _shinyTiles[i];
                        handle.DrawRect(box, new Color(1f, 1f, 1f, shine));
                    }
                }

                var spriteHandle = new TransformedWorldHandle(handle, matrix, _wetSpriteShader);
                foreach (var (sprite, position, rotation) in _wetSprites)
                {
                    _sprite.RenderSprite(sprite, spriteHandle, eyeRotation, rotation, position);
                }

                var coverHandle = new TransformedWorldHandle(handle, matrix, _wetCoverShader);
                foreach (var (sprite, position, rotation) in _coverSprites)
                {
                    _sprite.RenderSprite(sprite, coverHandle, eyeRotation, rotation, position);
                }
            },
            Color.Transparent);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
        _shinyGrids.Clear();
        _shinyTiles.Clear();
        _wetSprites.Clear();
        _coverSprites.Clear();
        return res.Wet.Texture;
    }

    private bool CollectWet(MapId mapId, Box2Rotated worldBounds, Box2 worldAABB)
    {
        _shinyGrids.Clear();
        _shinyTiles.Clear();
        _wetSprites.Clear();
        _coverSprites.Clear();

        _wetGrids.Clear();
        _map.FindGridsIntersecting(mapId, worldBounds, ref _wetGrids);
        foreach (var grid in _wetGrids)
        {
            var start = _shinyTiles.Count;
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid, worldBounds);
            while (tiles.MoveNext(out var tileRef))
            {
                if (_tileDefs[tileRef.Tile.TypeId] is not ContentTileDefinition { Shine: > 0f } def
                    || HidesFloor(grid, tileRef.GridIndices))
                    continue;

                var bounds = _lookup.GetLocalBounds(tileRef, grid.Comp.TileSize);
                _shinyTiles.Add((bounds, Math.Clamp(def.Shine, 0f, 1f)));
            }

            if (_shinyTiles.Count > start)
                _shinyGrids.Add((_xform.GetWorldMatrix(grid.Owner), start, _shinyTiles.Count - start));
        }

        _puddles.Clear();
        _lookup.GetEntitiesIntersecting(mapId,
            worldAABB.Enlarged(1f),
            _puddles,
            LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var puddle in _puddles)
        {
            if (!_spriteQuery.TryComp(puddle.Owner, out var sprite) || !sprite.Visible)
                continue;

            var (position, rotation) = _xform.GetWorldPositionRotation(puddle.Owner);
            _wetSprites.Add(((puddle.Owner, sprite), position, rotation));
        }

        _puddles.Clear();
        if (_shinyTiles.Count == 0 && _wetSprites.Count == 0)
            return false;

        CollectCovers(mapId, worldAABB);
        return true;
    }

    private void CollectCovers(MapId mapId, Box2 worldAABB)
    {
        _coverSprites.Clear();
        _coverCandidates.Clear();
        _lookup.GetEntitiesIntersecting(mapId,
            worldAABB.Enlarged(1f),
            _coverCandidates,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var sprite in _coverCandidates)
        {
            if (!sprite.Comp.Visible || sprite.Comp.DrawDepth <= (int) DrawDepth.Puddles)
                continue;

            var (position, rotation) = _xform.GetWorldPositionRotation(sprite.Owner);
            _coverSprites.Add((sprite, position, rotation));
        }

        _coverCandidates.Clear();
    }

    /// <summary>
    /// Закрыт ли тайл стеной, другим непрозрачным окклюдером или ковром, так что полировки не видно.
    /// </summary>
    private bool HidesFloor(Entity<MapGridComponent> grid, Vector2i indices)
    {
        var anchored = _map.GetAnchoredEntities(grid.Owner, grid.Comp, indices);
        while (anchored.MoveNext(out var uid))
        {
            if (_occluderQuery.TryComp(uid, out var occluder) && occluder.Enabled)
                return true;

            if (_tags.HasTag(uid.Value, CarpetTag))
                return true;
        }

        return false;
    }
}
