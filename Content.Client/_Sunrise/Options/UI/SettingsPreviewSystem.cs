using System.Numerics;
using Content.Client._Sunrise.Shaders.Bloom;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.ComponentTrees;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Sunrise.Options.UI;

public sealed partial class SettingsPreviewSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedLightTreeSystem _lights = default!;
    [Dependency] private OccluderSystem _occluders = default!;
    [Dependency] private BloomOverlayTreeSystem _bloom = default!;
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

    internal EntityUid CreateScene(HumanoidCharacterProfile? profile, bool damage,
        out MapId id, out EntityUid subject, out EntityUid neighbor, out EntityUid structure)
    {
        var map = _maps.CreateMap(out id);
        try
        {
            Comp<MapComponent>(map).LightingEnabled = true;
            _maps.SetAmbientLight(id, profile == null ? Color.FromHex("#191B29") : Color.White);
            var grid = _maps.CreateGridEntity(map);
            neighbor = structure = EntityUid.Invalid;
            if (profile == null)
                subject = CreateBagelBar(grid.Owner, grid.Comp);
            else
            {
                var floor = new Tile(_tiles["FloorSteel"].TileId);
                for (var x = -8; x <= 8; x++)
                for (var y = -2; y <= 4; y++)
                    _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), floor);

                subject = CreateDoll(profile, new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
                neighbor = CreateDoll(HumanoidCharacterProfile.DefaultWithSpecies(),
                    new EntityCoordinates(grid.Owner, -0.25f, 0.5f));
                if (damage)
                    structure = Spawn("CrateGenericSteel", new EntityCoordinates(grid.Owner, 1.65f, 0.5f));
            }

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

    private EntityUid CreateDoll(HumanoidCharacterProfile profile, EntityCoordinates coordinates)
    {
        var doll = new ProfilePreviewSpriteView();
        try
        {
            doll.LoadPreview(profile);
            _transform.SetCoordinates(doll.PreviewDummy, coordinates);
            return doll.PreviewDummy;
        }
        catch
        {
            doll.ClearPreview();
            throw;
        }
    }
}
