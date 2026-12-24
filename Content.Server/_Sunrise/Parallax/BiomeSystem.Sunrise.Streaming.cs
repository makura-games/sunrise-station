using System.Numerics;
using Content.Server._Sunrise.Parallax;
using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Parallax.Biomes;
using Robust.Shared;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Parallax;

public sealed partial class BiomeSystem
{
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private EntityQuery<BiomeStreamingComponent> _streamingQuery = default!;

    private static readonly TimeSpan UnloadScanInterval = TimeSpan.FromSeconds(1);

    private readonly List<Vector2> _viewers = new();
    private readonly PriorityQueue<Vector2i, float> _missingChunks = new();

    /// <summary>
    /// Закрепляет область: её чанки загрузятся в пределах бюджета и больше не выгрузятся.
    /// </summary>
    /// <param name="map">Карта с биомом.</param>
    /// <param name="area">Область в тайлах. Правая и верхняя границы в неё не входят.</param>
    public void PinArea(Entity<BiomeStreamingComponent> map, Box2i area)
    {
        var first = GetChunkOrigin(area.BottomLeft);
        var last = GetChunkOrigin(area.TopRight - Vector2i.One);

        for (var x = first.X; x <= last.X; x += ChunkSize)
        {
            for (var y = first.Y; y <= last.Y; y += ChunkSize)
            {
                var chunk = new Vector2i(x, y);

                if (map.Comp.PinnedChunks.Add(chunk))
                    map.Comp.PreloadQueue.Enqueue(chunk);
            }
        }
    }

    /// <summary>
    /// Грузит и выгружает чанки карты с <see cref="BiomeStreamingComponent"/> в пределах бюджета.
    /// </summary>
    /// <returns><see langword="false"/>, если карта работает как обычно.</returns>
    private bool TryUpdateStreaming(Entity<BiomeComponent, MapGridComponent> map)
    {
        if (!_streamingQuery.TryComp(map, out var streaming))
            return false;

        BuildMarkerChunks(map.Comp1, map, map.Comp2, map.Comp1.Seed);

        var budget = _configManager.GetCVar(SunriseCCVars.BiomeStreamLoadChunks);
        budget = LoadRequestedChunks(map, budget);
        LoadPinnedChunks(map, streaming, budget);
        UnloadIdleChunks(map, streaming);
        return true;
    }

    /// <summary>
    /// Грузит чанки вокруг наблюдателей от ближних к дальним. Видимые не ждут, даже если бюджет кончился.
    /// </summary>
    /// <returns>Остаток бюджета.</returns>
    private int LoadRequestedChunks(Entity<BiomeComponent, MapGridComponent> map, int budget)
    {
        _viewers.Clear();
        _missingChunks.Clear();

        foreach (var chunk in _activeChunks[map.Comp1])
        {
            if (map.Comp1.LoadedChunks.Contains(chunk))
                continue;

            if (_viewers.Count == 0)
                CollectViewers(map);

            _missingChunks.Enqueue(chunk, GetViewerDistance(chunk));
        }

        // Клиент видит квадрат со стороной net.pvs_range, дальше всего от наблюдателя его углы.
        var visibleRange = _configManager.GetCVar(CVars.NetMaxUpdateRange) / MathF.Sqrt(2f);

        while (_missingChunks.TryDequeue(out var chunk, out var distance) &&
               (budget > 0 || distance <= visibleRange))
        {
            LoadStreamedChunk(map, chunk);
            budget--;
        }

        return budget;
    }

    private void LoadPinnedChunks(
        Entity<BiomeComponent, MapGridComponent> map,
        BiomeStreamingComponent streaming,
        int budget)
    {
        while (budget > 0 && streaming.PreloadQueue.TryDequeue(out var chunk))
        {
            if (map.Comp1.LoadedChunks.Contains(chunk))
                continue;

            LoadStreamedChunk(map, chunk);
            budget--;
        }
    }

    private void LoadStreamedChunk(Entity<BiomeComponent, MapGridComponent> map, Vector2i chunk)
    {
        map.Comp1.LoadedChunks.Add(chunk);
        LoadChunkMarkers(map.Comp1, map, map.Comp2, chunk, map.Comp1.Seed);
        LoadChunk(map.Comp1, map, map.Comp2, chunk, map.Comp1.Seed);
    }

    private void UnloadIdleChunks(Entity<BiomeComponent, MapGridComponent> map, BiomeStreamingComponent streaming)
    {
        var requested = _activeChunks[map.Comp1];

        if (streaming.NextUnloadScan <= _timing.CurTime)
        {
            streaming.NextUnloadScan = _timing.CurTime + UnloadScanInterval;
            QueueIdleChunks(map.Comp1, streaming, requested);
        }

        var budget = _configManager.GetCVar(SunriseCCVars.BiomeStreamUnloadChunks);

        while (budget > 0 && streaming.UnloadQueue.TryDequeue(out var chunk))
        {
            streaming.IdleSince.Remove(chunk);

            if (requested.Contains(chunk) || streaming.PinnedChunks.Contains(chunk))
                continue;

            map.Comp1.LoadedChunks.Remove(chunk);
            UnloadChunk(map.Comp1, map, map.Comp2, chunk, map.Comp1.Seed, _tiles);
            budget--;
        }
    }

    private void QueueIdleChunks(BiomeComponent biome, BiomeStreamingComponent streaming, HashSet<Vector2i> requested)
    {
        streaming.UnloadQueue.Clear();

        foreach (var chunk in biome.LoadedChunks)
        {
            if (requested.Contains(chunk) || streaming.PinnedChunks.Contains(chunk))
                streaming.IdleSince.Remove(chunk);
            else if (!streaming.IdleSince.TryGetValue(chunk, out var since))
                streaming.IdleSince.Add(chunk, _timing.CurTime);
            else if (since + streaming.UnloadDelay <= _timing.CurTime)
                streaming.UnloadQueue.Enqueue(chunk);
        }
    }

    private void CollectViewers(EntityUid map)
    {
        foreach (var viewer in _handledEntities)
        {
            if (_xformQuery.TryComp(viewer, out var xform) && xform.MapUid == map && CanLoad(viewer))
                _viewers.Add(_transform.GetWorldPosition(xform));
        }
    }

    private float GetViewerDistance(Vector2i chunk)
    {
        var bounds = new Box2i(chunk, chunk + ChunkSize);
        var distance = float.MaxValue;

        foreach (var viewer in _viewers)
        {
            distance = MathF.Min(distance, BiomeZoneLayer.GetDistance(bounds, viewer));
        }

        return distance;
    }
}
