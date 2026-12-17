using Content.Shared.Decals;
using Robust.Shared.GameStates;
using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Photography;

[Serializable, NetSerializable]
public enum PhotoVisual : byte
{
    Sprite,
    OpenDoor,
    ClosedDoor,
}

[Serializable, NetSerializable]
public readonly record struct PhotoLayer(
    PhotoVisual Visual,
    Vector2 Position,
    [field: NonSerialized] byte Order = 0,
    [field: NonSerialized] string? Prototype = null,
    float Rotation = 0,
    bool Anchored = false,
    int ParentIndex = -1,
    string? Container = null,
    int Grid = -1);

[Serializable, NetSerializable]
public readonly record struct PhotoTile(string Id, Vector2 Position, byte Variant, byte RotationMirroring = 0, Color? Roof = null, int Grid = 0);

/// <summary>Положение локального начала грида в системе координат камеры.</summary>
[Serializable, NetSerializable]
public readonly record struct PhotoGrid(Vector2 Origin, float Rotation);

[Serializable, NetSerializable]
public readonly record struct PhotoDecal(int Grid, Decal Decal);

/// <summary>
/// Значения копируются на тике съёмки. Индексы маски идут слева направо от верхней строки.
/// </summary>
[Serializable, NetSerializable]
public sealed class PhotoSnapshot
{
    public const int Side = 3;
    public const int CaptureSide = 7;
    public const int MaxLayers = 2048;
    public const int MaxBytes = 512 * 1024;
    public const byte CurrentVersion = 8;
    public readonly byte Version = CurrentVersion;
    public readonly byte Size = Side;
    // Сводная маска для проверки непустого кадра. Точные границы видимости строит движок.
    public readonly ushort VisibleMask;
    // Обзор ИИ задаётся клетками относительно начала единственного грида снимка.
    // У обычной камеры границы обзора восстанавливает FOV движка.
    public readonly Vector2i[]? AiTiles;
    public readonly Vector2 ViewerOffset;
    public readonly bool LightingEnabled;
    public readonly Color AmbientLight;
    public readonly GameState? Frame;
    public readonly string? Parallax;
    public readonly PhotoGrid[] Grids;
    private readonly PhotoDecal[] _decals;
    public IEnumerable<PhotoDecal> Decals => Enumerate(_decals);
    private readonly PhotoTile[] _tiles;
    private readonly PhotoLayer[] _layers;

    public IEnumerable<PhotoTile> Tiles => Enumerate(_tiles);
    public IEnumerable<PhotoLayer> Layers
    {
        get
        {
            if (Frame == null)
            {
                foreach (var layer in _layers)
                    yield return layer;
                yield break;
            }

            foreach (var (layer, _) in ReplayLayers())
                yield return layer;
        }
    }

    public IEnumerable<(PhotoLayer Layer, EntityState State)> ReplayLayers()
    {
        if (Frame == null)
            yield break;

        var index = 0;
        foreach (var state in Frame.EntityStates.Value)
        {
            var layer = _layers[index++];
            foreach (var change in state.ComponentChanges.Value)
            {
                if (change.State is MetaDataComponentState metadata)
                    layer = layer with { Prototype = metadata.PrototypeId };
            }
            yield return (layer, state);
        }
    }

    private static IEnumerable<T> Enumerate<T>(T[] source)
    {
        foreach (var layer in source)
            yield return layer;
    }

    public PhotoSnapshot(ushort visibleMask, List<PhotoTile> tiles, List<PhotoLayer> layers, GameState? frame = null, List<PhotoDecal>? decals = null,
        bool lightingEnabled = false, Color ambientLight = default, List<PhotoGrid>? grids = null, string? parallax = null,
        Vector2 viewerOffset = default, Vector2i[]? aiTiles = null)
    {
        Grids = grids?.ToArray() ?? Array.Empty<PhotoGrid>();
        ViewerOffset = viewerOffset;
        AiTiles = aiTiles;
        Parallax = parallax;
        VisibleMask = visibleMask;
        LightingEnabled = lightingEnabled;
        AmbientLight = ambientLight;
        _tiles = tiles.ToArray();
        _layers = layers.ToArray();
        Frame = frame;
        _decals = decals?.ToArray() ?? Array.Empty<PhotoDecal>();
    }
}

/// <summary>
/// Сервер сообщает автору, какую ссылку открыть после съёмки.
/// </summary>
[Serializable, NetSerializable]
public sealed class PhotoPreviewEvent(PhotoLink link, bool reload = false) : EntityEventArgs
{
    public readonly PhotoLink Link = link;
    public readonly bool Reload = reload;
}
