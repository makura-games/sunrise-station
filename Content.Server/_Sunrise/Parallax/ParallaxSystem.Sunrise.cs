using Content.Shared.Parallax;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Server.Parallax;

public sealed partial class ParallaxSystem
{
    [Dependency] private SharedMapSystem _maps = default!;

    public bool TryReplace(MapId mapId, string value, out string? previous)
    {
        previous = null;
        var map = _maps.GetMapOrInvalid(mapId);
        if (!map.IsValid() || TerminatingOrDeleted(map))
            return false;

        previous = CompOrNull<ParallaxComponent>(map)?.Parallax;
        var component = EnsureComp<ParallaxComponent>(map);
        component.Parallax = value;
        Dirty(map, component);
        return true;
    }

    /// <summary>Сохраняет более поздние изменения других систем.</summary>
    public void Restore(MapId mapId, string expected, string? previous)
    {
        var map = _maps.GetMapOrInvalid(mapId);
        if (!map.IsValid() || TerminatingOrDeleted(map) ||
            !TryComp<ParallaxComponent>(map, out var component) || component.Parallax != expected)
            return;

        if (previous == null)
        {
            RemComp<ParallaxComponent>(map);
            return;
        }

        component.Parallax = previous;
        Dirty(map, component);
    }
}
