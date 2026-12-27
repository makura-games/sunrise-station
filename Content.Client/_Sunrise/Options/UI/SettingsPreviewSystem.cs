using System.Linq;
using Content.Client.Decals.Overlays;
using Content.Client.Light;
using Content.Client.Parallax;
using Robust.Shared.Enums;
using Robust.Client.Graphics;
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
    [Dependency] private IOverlayManager _overlays = default!;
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

    internal void RenderFrame(Action render, Overlay sceneOverlay)
    {
        const OverlaySpace screen = OverlaySpace.ScreenSpace | OverlaySpace.ScreenSpaceBelowWorld;
        var hidden = _overlays.AllOverlays.Where(overlay =>
            (overlay.Space & ~screen) != 0 &&
            overlay is not (DecalOverlay or ParallaxOverlay or RoofOverlay or TileEmissionOverlay
                or BeforeLightTargetOverlay or LightBlurOverlay or AfterLightTargetOverlay)).ToArray();
        try
        {
            foreach (var overlay in hidden)
                _overlays.RemoveOverlay(overlay);
            _overlays.AddOverlay(sceneOverlay);
            render();
        }
        finally
        {
            _overlays.RemoveOverlay(sceneOverlay);
            foreach (var overlay in hidden)
                _overlays.AddOverlay(overlay);
        }
    }
}
