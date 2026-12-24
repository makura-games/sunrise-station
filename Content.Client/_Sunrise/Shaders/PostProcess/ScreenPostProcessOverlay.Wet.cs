using System.Numerics;
using Content.Client._Sunrise.Graphics;
using Content.Client.Clickable;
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
    private static readonly ProtoId<ShaderPrototype> ReflectionSourceShader = "SunriseReflectionSource";
    private static readonly ProtoId<TagPrototype> CarpetTag = "Carpet";

    private const float WetScale = 0.25f;
    private const float ReflectionSourceTiles = 2.75f;
    private const float ReflectionGlowTiles = 1.75f;
    private const int GlossCellPixels = 16;

    [Dependency] private IClickMapManager _clickMaps = default!;
    private SpriteOpaqueBounds _reflectionBounds = default!;
    private ShaderInstance _wetMaskShader = default!;
    private ShaderInstance _wetCoverShader = default!;
    private ShaderInstance _reflectionSourceShader = default!;
    private ShaderInstance _occludedReflectionShader = default!;
    private OccluderSystem _occluders = default!;
    private TagSystem _tags = default!;
    private EntityQuery<SpriteComponent> _spriteQuery;
    private EntityQuery<OccluderComponent> _occluderQuery;

    private List<Entity<MapGridComponent>> _wetGrids = [];
    private readonly HashSet<Entity<PuddleComponent>> _puddles = new();
    private readonly CellMask _glossCells = new();
    private readonly List<(Matrix3x2 Transform, int Start, int Count)> _shinyGrids = new();
    private readonly List<(Box2 Box, float Shine)> _shinyTiles = new();
    private readonly List<(Entity<SpriteComponent> Sprite, Vector2 Position, Angle Rotation)> _wetSprites = new();
    private readonly List<(Entity<SpriteComponent> Sprite, Vector2 Position, Angle Rotation, Box2 ScreenBounds)> _coverSprites = new();

    private void InitializeWet()
    {
        _reflectionBounds = new SpriteOpaqueBounds(_clickMaps, exact: true);
        _occluders = _entMan.System<OccluderSystem>();
        _reflectionSourceShader = _proto.Index(ReflectionSourceShader).InstanceUnique();
        _reflectionSourceShader.SetParameter("occluded", 0f);
        _occludedReflectionShader = _proto.Index(ReflectionSourceShader).InstanceUnique();
        _occludedReflectionShader.SetParameter("occluded", 1f);
        _occludedReflectionShader.SetParameter("fovEnabled", 0f);
        _tags = _entMan.System<TagSystem>();
        _spriteQuery = _entMan.GetEntityQuery<SpriteComponent>();
        _occluderQuery = _entMan.GetEntityQuery<OccluderComponent>();

        _wetCoverShader = _proto.Index(WetCoverShader).Instance();
        _wetMaskShader = _proto.Index(WetMaskShader).Instance();
    }

    /// <summary>
    /// Рисует полированные тайлы и лужи в мягкую маску, альфа которой задаёт глянцевость пола.
    /// Возвращает null, если в обзоре нет глянцевого пола.
    /// </summary>
    private Texture? DrawWet(in OverlayDrawArgs args, out Texture? strip)
    {
        strip = null;
        if (!CollectWet(args.MapId, args.WorldBounds, args.WorldAABB))
            return null;

        var viewport = args.Viewport;
        // Край спрайта задаёт ось отражения. Ошибка в один пиксель сдвигает отражение на два.
        var screenSize = FloorReflections ? viewport.Size : ScaledSize(viewport, WetScale);
        var eye = viewport.Eye!;
        var view = viewport.RenderTarget.GetWorldToLocalMatrix(eye, viewport.RenderScale)
                   * Matrix3x2.CreateScale(screenSize / (Vector2) viewport.Size);
        var pixelsPerTile = FloorReflections ? eye.Scale.Y * viewport.RenderScale.Y * EyeManager.PixelsPerMeter : 0f;
        var (size, matrix, padding) = GetReflectionProjection(screenSize, view, pixelsPerTile);

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Wet?.Size != size)
        {
            res.Wet?.Dispose();
            res.Wet = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                FloorReflections ? default : SmoothSampling,
                name: "sunrise-wet-floor");
        }

        var handle = args.WorldHandle;
        var eyeRotation = eye.Rotation;
        var captureBounds = args.WorldAABB;
        if (padding > 0 && Matrix3x2.Invert(matrix, out var inverse))
            captureBounds = inverse.TransformBox(Box2.FromDimensions(Vector2.Zero, size));

        MarkGloss(matrix, eyeRotation, size, padding, ReflectionSourceTiles * pixelsPerTile);
        CollectCovers(args.MapId, captureBounds, matrix, eyeRotation);
        if (padding > 0)
            strip = DrawReflectionStrip(args, res, new Vector2i(size.X, padding), matrix);

        handle.RenderInRenderTarget(res.Wet,
            () =>
            {
                handle.UseShader(_wetMaskShader);
                foreach (var (transform, start, count) in _shinyGrids)
                {
                    handle.SetTransform(Matrix3x2.Multiply(transform, matrix));
                    for (var i = start; i < start + count; i++)
                    {
                        var (box, shine) = _shinyTiles[i];
                        handle.DrawRect(box, new Color(1f, 1f, 1f, shine));
                    }
                }

                var spriteHandle = new TransformedWorldHandle(handle, matrix, _wetMaskShader);
                foreach (var (sprite, position, rotation) in _wetSprites)
                {
                    _sprite.RenderSprite(sprite, spriteHandle, eyeRotation, rotation, position);
                }

                var coverHandle = new TransformedWorldHandle(handle, matrix, _wetCoverShader);
                foreach (var (sprite, position, rotation, _) in _coverSprites)
                {
                    // Считаем общую границу всех слоёв сразу в осях камеры. При повороте камеры
                    // проекция прямоугольника в мировых координатах дала бы зазор под ногами.
                    coverHandle.MaskColor = FloorReflections && _reflectionBounds.TryGetSpriteWorldAabb(
                        sprite, Vector2.Zero, rotation + eyeRotation, Angle.Zero, out var bounds)
                        ? ReflectionMarker(size.Y, Vector2.Transform(position, matrix).Y, bounds.Bottom, pixelsPerTile)
                        : Color.Black;
                    _sprite.RenderSprite(sprite, coverHandle, eyeRotation, rotation, position);
                }
            },
            default(Color));

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
        _shinyGrids.Clear();
        _shinyTiles.Clear();
        _wetSprites.Clear();
        _coverSprites.Clear();
        return res.Wet.Texture;
    }

    // Пиксель на расстоянии d под осью читает источник на 2d выше себя.
    // При затухании до 1,35 тайла оставляем ещё 0,05 тайла под размытие.
    internal static (Vector2i Size, Matrix3x2 Matrix, int Padding) GetReflectionProjection(
        Vector2i screenSize, Matrix3x2 view, float pixelsPerTile)
    {
        // Округляем блоками, чтобы при плавном зуме не пересоздавать цели из-за каждого пикселя.
        var padding = 16 * (int) MathF.Ceiling(ReflectionSourceTiles * pixelsPerTile / 16);
        view.M32 += padding;
        return (screenSize + new Vector2i(0, padding), view, padding);
    }

    private Texture DrawReflectionStrip(in OverlayDrawArgs args, CachedResources res, Vector2i size, Matrix3x2 matrix)
    {
        if (res.ReflectionStrip?.Size != size)
        {
            res.ReflectionStrip?.Dispose();
            res.ReflectionStrip = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "sunrise-reflection-strip");
        }

        var viewport = args.Viewport;
        var eye = viewport.Eye!;
        var fov = eye.DrawFov && _lightManager.DrawHardFov;
        var handle = args.WorldHandle;
        var map = args.MapId;
        args.WorldBounds.GetCorners(out var bottomLeft, out var bottomRight, out _, out var topLeft);
        _reflectionSourceShader.SetParameter("LIGHT_TEXTURE", viewport.LightRenderTarget.Texture);
        _reflectionSourceShader.SetParameter("FOV_TEXTURE", viewport.FovRenderTarget.Texture);
        _reflectionSourceShader.SetParameter("fovEnabled", fov ? 1f : 0f);
        _reflectionSourceShader.SetParameter("origin", topLeft - eye.Position.Position);
        _reflectionSourceShader.SetParameter("axisX", bottomRight - bottomLeft);
        _reflectionSourceShader.SetParameter("axisY", (topLeft - bottomLeft) * (size.Y / (float) viewport.Size.Y));

        _occludedReflectionShader.SetParameter("LIGHT_TEXTURE", viewport.LightRenderTarget.Texture);
        _occludedReflectionShader.SetParameter("FOV_TEXTURE", viewport.FovRenderTarget.Texture);

        handle.RenderInRenderTarget(res.ReflectionStrip, () =>
        {
            TransformedWorldHandle? hiddenHandle = null;
            var stripHandle = new TransformedWorldHandle(handle, matrix, _reflectionSourceShader);
            foreach (var (sprite, position, rotation, bounds) in _coverSprites)
            {
                // Рисуем только полосу над кадром. Постшейдер может скрывать спрайт от игрока.
                if (bounds.Bottom >= size.Y || bounds.Top <= 0 || _sprite.GetPostShaders(sprite.Comp).Count != 0)
                    continue;

                // За границей кадра в карте FOV могут отсутствовать окклюдеры.
                // Сохраняем цвет закрытого спрайта для пола, но запрещаем ему давать ореол.
                var blocked = fov && Vector2.Transform(position, matrix).Y < size.Y &&
                              !_occluders.InRangeUnoccluded(eye.Position, new MapCoordinates(position, map), 0f, sprite.Owner,
                                  static (occluder, self) => occluder.Owner == self);
                var source = blocked
                    ? hiddenHandle ??= new TransformedWorldHandle(handle, matrix, _occludedReflectionShader)
                    : stripHandle;
                source.UseShader(null);
                _sprite.RenderSprite(sprite, source, eye.Rotation, rotation, position);
            }
        }, default(Color));

        return res.ReflectionStrip.Texture;
    }

    // Текстура отсчитывает строки снизу. RG хранят целую координату границы между пикселями,
    // B отличает силуэт от пола. Альфу шейдер обнуляет независимо от наличия отражения.
    internal static Color ReflectionMarker(int height, float screenY, float bottom, float pixelsPerTile)
    {
        var axis = (int) MathF.Floor(height - screenY + bottom * pixelsPerTile + 0.5f);
        if (axis <= 0 || axis >= height)
            return Color.Black;

        return new Color((byte) (axis & 255), (byte) (axis >> 8), 255, 255);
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
        return _shinyTiles.Count != 0 || _wetSprites.Count != 0;
    }

    /// <summary>
    /// Отмечает участки маски, где шейдер прочитает накрывающие спрайты: сам глянец
    /// и <paramref name="reach"/> пикселей над ним, откуда берутся отражения.
    /// </summary>
    private void MarkGloss(Matrix3x2 matrix, Angle eyeRotation, Vector2i size, int padding, float reach)
    {
        _glossCells.Reset(size, FloorReflections ? GlossCellPixels : (int) (GlossCellPixels * WetScale));

        // Из полосы над кадром берётся и свечение ламп, поэтому её спрайты нужны все.
        if (padding > 0)
            _glossCells.Mark(Box2.FromDimensions(Vector2.Zero, new Vector2(size.X, padding)));

        foreach (var (transform, start, count) in _shinyGrids)
        {
            var toMask = Matrix3x2.Multiply(transform, matrix);
            for (var i = start; i < start + count; i++)
            {
                Mark(toMask.TransformBox(_shinyTiles[i].Box));
            }
        }

        foreach (var (sprite, position, rotation) in _wetSprites)
        {
            Mark(matrix.TransformBox(_sprite.CalculateBounds(sprite, position, rotation, eyeRotation)));
        }

        // В маске Y растёт вниз, поэтому место над глянцем лежит за нижней границей Box2.
        void Mark(Box2 box)
        {
            box.Bottom -= reach;
            _glossCells.Mark(box);
        }
    }

    // Спрайты вдали от глянца в маске ничего не меняют, а их отрисовка стоила бы второго прохода по всему кадру.
    private void CollectCovers(MapId mapId, Box2 worldAABB, Matrix3x2 matrix, Angle eyeRotation)
    {
        _coverSprites.Clear();
        _spriteTree.QueryAabb(_nearbySprites, mapId, worldAABB.Enlarged(1f));
        foreach (var (uid, sprite, xform) in _nearbySprites)
        {
            if (sprite.Color.A <= 0f || sprite.DrawDepth <= (int) DrawDepth.Puddles)
                continue;

            var (position, rotation) = _xform.GetWorldPositionRotation(xform);
            var screenBounds = matrix.TransformBox(_sprite.CalculateBounds((uid, sprite), position, rotation, eyeRotation));
            if (_glossCells.Intersects(screenBounds))
                _coverSprites.Add(((uid, sprite), position, rotation, screenBounds));
        }

        _nearbySprites.Clear();
        if (!FloorReflections)
            return;

        // В пересечении остаётся ось того же спрайта, что и цвет в кадре Clyde.
        _coverSprites.Sort(static (a, b) =>
        {
            var order = a.Sprite.Comp.DrawDepth.CompareTo(b.Sprite.Comp.DrawDepth);
            if (order != 0)
                return order;

            order = a.Sprite.Comp.RenderOrder.CompareTo(b.Sprite.Comp.RenderOrder);
            if (order != 0)
                return order;

            order = a.ScreenBounds.Top.CompareTo(b.ScreenBounds.Top);
            return order != 0 ? order : a.Sprite.Owner.CompareTo(b.Sprite.Owner);
        });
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
