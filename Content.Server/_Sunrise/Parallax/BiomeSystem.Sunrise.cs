using System.Diagnostics.CodeAnalysis;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Parallax;

public sealed partial class BiomeSystem
{
    [Dependency] private DamageableSystem _damageable = default!;

    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;

    /// <summary>
    /// Сколько компонентов у нетронутой сущности биома сразу после появления.
    /// </summary>
    private readonly Dictionary<EntProtoId, int> _pristineComponents = new();

    /// <summary>
    /// Заменяет все слои биома. Уже загруженные чанки остаются прежними.
    /// </summary>
    public void SetLayers(Entity<BiomeComponent> ent, List<IBiomeLayer> layers)
    {
        ClearTemplate(ent, ent.Comp, false);
        ent.Comp.Layers.AddRange(layers);
        Dirty(ent);
    }

    /// <summary>
    /// Оставляет в круге голую землю: убирает оттуда скалы, лаву и декали биома и не даёт им вернуться.
    /// </summary>
    /// <param name="map">Карта с биомом.</param>
    /// <param name="centre">Тайл в центре круга.</param>
    /// <param name="radius">Радиус в тайлах. Ноль - только центральный тайл.</param>
    public void ReserveArea(Entity<BiomeComponent, MapGridComponent> map, Vector2i centre, int radius)
    {
        _tiles.Clear();

        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                if (x * x + y * y > radius * radius)
                    continue;

                var indices = centre + new Vector2i(x, y);
                var chunk = GetChunkOrigin(indices);

                map.Comp1.ModifiedTiles.GetOrNew(chunk).Add(indices);
                ClearTile(map, chunk, indices);

                // Помеченный тайл биом уже не поставит, поэтому землю кладём сами.
                if (TryGetMissingTile(map, indices, out var tile))
                    _tiles.Add((indices, tile.Value));
            }
        }

        _mapSystem.SetTiles(map, map.Comp2, _tiles);
        _tiles.Clear();
    }

    /// <summary>
    /// Свободен ли тайл: на нём нет ничего закреплённого, и биом не поставит туда скалу или лаву.
    /// Работает и для незагруженных чанков.
    /// </summary>
    public bool IsBiomeTileFree(Entity<BiomeComponent, MapGridComponent> map, Vector2i indices)
    {
        if (_mapSystem.GetAnchoredEntities(map, map.Comp2, indices).MoveNext(out _))
            return false;

        var chunk = GetChunkOrigin(indices);

        // Загруженный чанк уже расставил свои сущности, а помеченные тайлы биом обходит.
        if (map.Comp1.LoadedChunks.Contains(chunk) ||
            map.Comp1.ModifiedTiles.TryGetValue(chunk, out var modified) && modified.Contains(indices))
        {
            return true;
        }

        return !TryGetEntity(indices, map.Comp1, (map.Owner, map.Comp2), out _);
    }

    /// <summary>
    /// Та ли это скала, руда или лава, которую биом сам ставит на этот тайл. Узнаёт и ту, что пережила выгрузку чанка.
    /// Спрашивать нужно, пока на тайле лежит природная земля.
    /// </summary>
    public bool IsBiomeEntity(Entity<BiomeComponent, MapGridComponent> map, Vector2i indices, EntityUid uid)
    {
        return TryGetEntity(indices, map.Comp1, (map.Owner, map.Comp2), out var natural) &&
               Prototype(uid)?.ID == natural;
    }

    /// <summary>
    /// Возвращает землю на пустой тайл загруженного чанка.
    /// </summary>
    public bool TryRestoreTile(Entity<BiomeComponent, MapGridComponent> map, Vector2i indices)
    {
        if (!map.Comp1.LoadedChunks.Contains(GetChunkOrigin(indices)) ||
            !TryGetMissingTile(map, indices, out var tile))
        {
            return false;
        }

        _mapSystem.SetTile(map, map.Comp2, indices, tile.Value);
        return true;
    }

    /// <summary>
    /// Загружены ли все чанки, которых касается область. Правая и верхняя границы в неё не входят.
    /// </summary>
    public bool IsAreaLoaded(Entity<BiomeComponent> map, Box2i area)
    {
        var first = GetChunkOrigin(area.BottomLeft);
        var last = GetChunkOrigin(area.TopRight - Vector2i.One);

        for (var x = first.X; x <= last.X; x += ChunkSize)
        {
            for (var y = first.Y; y <= last.Y; y += ChunkSize)
            {
                if (!map.Comp.LoadedChunks.Contains(new Vector2i(x, y)))
                    return false;
            }
        }

        return true;
    }

    private static Vector2i GetChunkOrigin(Vector2i indices)
    {
        return SharedMapSystem.GetChunkIndices(indices, ChunkSize) * ChunkSize;
    }

    /// <summary>
    /// Тайл биома для клетки, на которой сейчас пусто.
    /// </summary>
    private bool TryGetMissingTile(
        Entity<BiomeComponent, MapGridComponent> map,
        Vector2i indices,
        [NotNullWhen(true)] out Tile? tile)
    {
        tile = null;

        if (_mapSystem.TryGetTile(map.Comp2, indices, out var current) && !current.IsEmpty)
            return false;

        return TryGetTile(indices, map.Comp1.Layers, map.Comp1.Seed, (map.Owner, map.Comp2), out tile);
    }

    private void ClearTile(Entity<BiomeComponent, MapGridComponent> map, Vector2i chunk, Vector2i indices)
    {
        map.Comp1.LoadedEntities.TryGetValue(chunk, out var entities);

        foreach (var ent in _mapSystem.GetAnchoredEntities(map, map.Comp2, indices))
        {
            // Повреждённая скала переживает выгрузку чанка, но загруженной больше не числится.
            if (entities?.Remove(ent) != true && !IsBiomeEntity(map, indices, ent))
                continue;

            // Биом ставит на тайл не больше одной сущности.
            Del(ent);
            break;
        }

        if (!map.Comp1.LoadedDecals.TryGetValue(chunk, out var decals))
            return;

        foreach (var (decal, tile) in decals)
        {
            if (tile != indices)
                continue;

            decals.Remove(decal);
            _decals.RemoveDecal(map, decal);
        }
    }

    private void RememberPristine(EntityUid map, EntityUid ent, EntProtoId prototype)
    {
        if (!_streamingQuery.HasComp(map))
            return;

        // Сущность с содержимым не отличить от той, в которую что-то положил игрок. Такие не выгружаются.
        if (_xformQuery.TryComp(ent, out var xform) && xform.ChildCount == 0)
            _pristineComponents[prototype] = EntityManager.ComponentCount(ent);
    }

    /// <summary>
    /// Осталась ли сущность биома такой, какой появилась, и можно ли удалить её, чтобы потом создать заново.
    /// На картах без <see cref="BiomeStreamingComponent"/> решает прежняя проверка.
    /// </summary>
    private bool IsPristine(Entity<MapGridComponent> grid, Vector2i tile, EntityUid ent)
    {
        if (!_streamingQuery.HasComp(grid))
            return EntityManager.IsDefault(ent);

        if (Prototype(ent) is not { } prototype ||
            !_pristineComponents.TryGetValue(prototype, out var components) ||
            components != EntityManager.ComponentCount(ent) ||
            Transform(ent).ChildCount > 0)
        {
            return false;
        }

        if (_damageableQuery.TryComp(ent, out var damageable) &&
            _damageable.TryGetDamageGreaterThan((ent, damageable), FixedPoint2.Zero, out _))
        {
            return false;
        }

        // Без скалы закреплённая на ней вещь повисла бы в воздухе.
        foreach (var other in _mapSystem.GetAnchoredEntities(grid, tile))
        {
            if (other != ent)
                return false;
        }

        return true;
    }
}
