using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Parallax.Biomes;

public abstract partial class SharedBiomeSystem
{
    /// <summary>
    /// Предел кэша. На клиенте каждое состояние биома приносит новые экземпляры шумов.
    /// </summary>
    private const int NoiseCacheLimit = 1024;

    private static readonly BiomeDummyLayer OutsideZones = new();

    // Маркеры биома считаются параллельно, поэтому оба кэша потокобезопасны.
    private readonly ConcurrentDictionary<(FastNoiseLite Source, int Seed), FastNoiseLite> _noiseCache = new();
    private readonly ConcurrentDictionary<ProtoId<BiomeTemplatePrototype>, BiomeMetaLayer> _zoneTemplates = new();

    /// <summary>
    /// Зона, в которой лежит тайл. Пусто, если он дальше последней зоны.
    /// </summary>
    public BiomeZone? GetZone(BiomeZoneLayer layer, Vector2i indices, int seed)
    {
        var distance = BiomeZoneLayer.GetDistance(layer.Bounds, indices + Vector2Helpers.Half);
        distance += GetNoise(layer.Noise, seed).GetNoise(indices.X, indices.Y) * layer.Distortion;

        foreach (var zone in layer.Zones)
        {
            if (zone.MaxDistance is not { } maxDistance || distance <= maxDistance)
                return zone;
        }

        return null;
    }

    /// <summary>
    /// Заменяет слой зон вложенным шаблоном той зоны, в которой лежит тайл. Остальные слои возвращает как есть.
    /// </summary>
    private IBiomeLayer ResolveLayer(IBiomeLayer layer, Vector2i indices, int seed)
    {
        if (layer is not BiomeZoneLayer zones)
            return layer;

        if (GetZone(zones, indices, seed) is not { } zone)
            return OutsideZones;

        return _zoneTemplates.GetOrAdd(zone.Biome, static biome => new BiomeMetaLayer { Template = biome });
    }

    private float SampleLayer(IBiomeLayer layer, FastNoiseLite noise, Vector2i indices, int seed)
    {
        float x = indices.X;
        float y = indices.Y;

        if (layer is BiomeVeinLayer { Warp: { } warp })
            GetNoise(warp, seed).DomainWarp(ref x, ref y);

        return noise.GetNoise(x, y);
    }

    private bool TryGetVeinEntity(
        IBiomeLayer layer,
        Vector2i indices,
        int seed,
        [NotNullWhen(true)] out string? entity)
    {
        if (layer is not BiomeVeinLayer rock)
        {
            entity = null;
            return false;
        }

        foreach (var vein in rock.Veins)
        {
            if (GetNoise(vein.Noise, seed).GetNoise(indices.X, indices.Y) < vein.Threshold)
                continue;

            entity = vein.Entity;
            return true;
        }

        entity = rock.Entity;
        return true;
    }

    private void CacheNoise(FastNoiseLite source, FastNoiseLite noise)
    {
        if (_noiseCache.Count >= NoiseCacheLimit)
            _noiseCache.Clear();

        _noiseCache[(source, noise.GetSeed())] = noise;
    }
}
