using Content.Shared.Decals;

// ReSharper disable once CheckNamespace
namespace Content.Server.Decals;

public sealed partial class DecalSystem
{
    private static readonly IComparer<ushort> DescendingDecalIds =
        Comparer<ushort>.Create((left, right) => right.CompareTo(left));

    /// <summary>Удаляет декали одного чанка с однократным обновлением его сетевого состояния.</summary>
    public int RemoveDecals(EntityUid gridId, Vector2i chunkIndices, IReadOnlyList<ushort> decalIds)
    {
        if (!ChunkEntities.TryGetChunk(gridId, chunkIndices, out var chunk) ||
            !DecalChunkQuery.TryComp(chunk.Value.Owner, out var decals))
            return 0;

        var removed = 0;
        for (var i = 0; i < decalIds.Count; i++)
        {
            var id = decalIds[i];
        
            if (!decals.Decals.Remove(id))
                continue;
        
            FreeDecalId(decals, id);
            removed++;
        }

        if (removed > 0)
            DirtyChunk((chunk.Value.Owner, chunk.Value.Comp, decals));
        return removed;
    }

    /// <summary>Возвращает ID в отсортированный список без повторной сортировки всех свободных ID чанка.</summary>
    private static void InsertFreeDecalId(DecalChunkComponent chunk, ushort decalId)
    {
        if (decalId > DecalChunkComponent.MaxServerDecalId)
            return;

        var index = chunk.FreeDecalIds.BinarySearch(decalId, DescendingDecalIds);
        if (index < 0)
            chunk.FreeDecalIds.Insert(~index, decalId);
    }
}
