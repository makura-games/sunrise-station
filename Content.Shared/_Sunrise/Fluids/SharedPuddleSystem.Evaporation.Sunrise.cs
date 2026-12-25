using Content.Shared._Sunrise.Footprints;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Fluids;

public abstract partial class SharedPuddleSystem
{
    [Dependency] private EntityQuery<FootprintComponent> _footprintQuery = default!;

    /// <summary>
    /// Следы тайла лежат в одном растворе. Без множителя они сохли бы дольше, чем по отдельности.
    /// </summary>
    private int GetEvaporationMultiplier(EntityUid uid)
    {
        return _footprintQuery.TryComp(uid, out var footprint)
            ? Math.Max(1, footprint.Marks.Count)
            : 1;
    }
}
