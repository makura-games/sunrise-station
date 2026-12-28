using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.CollectiveMind;

/// <summary>
/// Изменяет каналы коллективного разума и синхронизирует только изменённый список.
/// </summary>
public sealed partial class SharedCollectiveMindSystem : EntitySystem
{
    /// <summary>Добавляет канал, сохраняя уникальность и порядок.</summary>
    public bool AddMind(Entity<CollectiveMindComponent?> ent, ProtoId<CollectiveMindPrototype> id)
    {
        var comp = ent.Comp ?? EnsureComp<CollectiveMindComponent>(ent);
        if (comp.Minds.Contains(id))
            return false;
        comp.Minds.Add(id);
        Dirty(ent, comp);
        return true;
    }

    /// <summary>Удаляет канал, не создавая отсутствующий компонент.</summary>
    public bool RemoveMind(Entity<CollectiveMindComponent?> ent, ProtoId<CollectiveMindPrototype> id)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !ent.Comp.Minds.Remove(id))
            return false;
        Dirty(ent, ent.Comp);
        return true;
    }

    /// <summary>Заменяет каналы уникальными значениями в порядке входной коллекции.</summary>
    public bool SetMinds(Entity<CollectiveMindComponent?> ent, IReadOnlyCollection<ProtoId<CollectiveMindPrototype>> ids)
    {
        var minds = new List<ProtoId<CollectiveMindPrototype>>(ids.Count);
        var seen = new HashSet<ProtoId<CollectiveMindPrototype>>();
        foreach (var id in ids)
        {
            if (seen.Add(id))
                minds.Add(id);
        }

        if (!Resolve(ent, ref ent.Comp, false) && minds.Count == 0)
            return false;
        var comp = ent.Comp ?? EnsureComp<CollectiveMindComponent>(ent);
        if (comp.Minds.Count == minds.Count)
        {
            var equal = true;
            for (var i = 0; i < minds.Count; i++)
                equal &= comp.Minds[i] == minds[i];
            if (equal)
                return false;
        }

        comp.Minds = minds;
        Dirty(ent, comp);
        return true;
    }
}
