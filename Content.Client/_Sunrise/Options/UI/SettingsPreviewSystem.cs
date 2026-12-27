using Content.Client._Sunrise.Shaders.Bloom;
using Robust.Client.GameObjects;
using Robust.Shared.ComponentTrees;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Sunrise.Options.UI;

public sealed partial class SettingsPreviewSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedLightTreeSystem _lights = default!;
    [Dependency] private OccluderSystem _occluders = default!;
    [Dependency] private BloomOverlayTreeSystem _bloom = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    internal void UpdateSceneSprites(EntityUid subject)
    {
        if (!TryComp(subject, out TransformComponent? transform) ||
            !TryComp(transform.ParentUid, out TransformComponent? grid))
            return;

        // Движок добавляет спрайты в очередь при отрисовке. Между кадрами превью
        // ставим их в ту же очередь вручную, чтобы не терять время анимации.
        using var children = grid.ChildEnumerator;
        while (children.MoveNext(out var uid))
            _sprites.ForceUpdate(uid);
    }

    internal EntityUid CreateScene(out MapId id, out EntityUid subject)
    {
        var map = _maps.CreateMap(out id);
        try
        {
            Comp<MapComponent>(map).LightingEnabled = true;
            _maps.SetAmbientLight(id, Color.FromHex("#191B29"));
            var grid = _maps.CreateGridEntity(map);
            subject = CreateBagelBar(grid.Owner, grid.Comp);

            _lights.UpdateTreePositions();
            _occluders.UpdateTreePositions();
            _bloom.UpdateTreePositions();
            return map;
        }
        catch
        {
            Del(map);
            throw;
        }
    }
}
