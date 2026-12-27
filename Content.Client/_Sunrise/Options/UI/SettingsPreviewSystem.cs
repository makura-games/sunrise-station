using System.Linq;
using Content.Client.Decals.Overlays;
using Content.Client.Light;
using Content.Client.Parallax;
using Robust.Shared.Enums;
using Robust.Client.Graphics;
using System.Numerics;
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

    internal EntityUid CreateScene(out MapId id)
    {
        var map = _maps.CreateMap(out id);
        try
        {
            Comp<MapComponent>(map).LightingEnabled = true;
            _maps.SetAmbientLight(id, Color.FromHex("#353748"));
            var grid = _maps.CreateGridEntity(map);
            var floor = new Tile(_tiles["FloorSteel"].TileId);
            var edge = new Tile(_tiles["Plating"].TileId);
            for (var x = -8; x <= 8; x++)
            for (var y = -2; y <= 4; y++)
            {
                _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), Math.Abs(x) >= 5 ? edge : floor);
            }

            for (var x = -8; x <= 8; x++)
                Spawn("WallSolid", new EntityCoordinates(grid.Owner, x + 0.5f, 1.5f));
            Spawn("AlwaysPoweredWallLight", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));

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
