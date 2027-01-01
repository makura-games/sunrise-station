using Content.Shared.Decals;
using Robust.Shared.GameStates;
using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Photography;

[Serializable, NetSerializable]
public readonly record struct PhotoLayer(
    Vector2 Position,
    string? Prototype = null,
    float Rotation = 0,
    bool Anchored = false,
    int ParentIndex = -1,
    string? Container = null,
    int Grid = -1);

[Serializable, NetSerializable]
public readonly record struct PhotoEntity(PhotoLayer Pose, ComponentChange[] Components);

[Serializable, NetSerializable]
public readonly record struct PhotoTile(string Id, Vector2i Cell, byte Variant, byte RotationMirroring, Color? Roof, int Grid);

/// <summary>Положение локального начала грида в системе координат камеры.</summary>
[Serializable, NetSerializable]
public readonly record struct PhotoGrid(Vector2 Origin, float Rotation);

[Serializable, NetSerializable]
public readonly record struct PhotoDecal(int Grid, Decal Decal);

// Координаты заданы в тайлах локального грида или карты. Центр кадра находится в HalfSide по обеим осям.
[Serializable, NetSerializable]
public sealed class PhotoSnapshot(
    PhotoTile[] tiles,
    PhotoEntity[] entities,
    PhotoDecal[] decals,
    PhotoGrid[] grids,
    bool lightingEnabled,
    Color ambientLight,
    string? parallax,
    Vector2 viewerOffset,
    Vector2i[]? aiTiles = null)
{
    public const int Side = 3;
    public const float HalfSide = Side / 2f;
    public const int CaptureSide = Side + 4;
    public const int MaxLayers = 2048;
    public const int MaxBytes = 512 * 1024;
    public readonly PhotoTile[] Tiles = tiles;
    public readonly PhotoEntity[] Entities = entities;
    public readonly PhotoDecal[] Decals = decals;
    public readonly PhotoGrid[] Grids = grids;
    public readonly bool LightingEnabled = lightingEnabled;
    public readonly Color AmbientLight = ambientLight;
    public readonly string? Parallax = parallax;
    public readonly Vector2i[]? AiTiles = aiTiles;
    public readonly Vector2 ViewerOffset = viewerOffset;
}
