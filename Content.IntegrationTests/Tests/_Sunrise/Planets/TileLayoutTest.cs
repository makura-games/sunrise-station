#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.TileLayouts;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Постройки из символов: что и куда ставится, что мешает их поставить и какие описания считаются ошибкой.
/// </summary>
[TestOf(typeof(TileLayoutSystem))]
public sealed class TileLayoutTest : GameTest
{
    private const string Camp = "SunriseTileLayoutTestCamp";
    private static readonly Angle SiteRotation = Angle.FromDegrees(30);

    // Центр постройки приходится на пробел, то есть на клетку, которую она не трогает.
    [TestPrototypes]
    private const string Prototypes = @"
- type: tileLayout
  id: SunriseTileLayoutTestCamp
  rows:
  - ""S C""
  - ""SFF""
  legend:
    S:
      tile: FloorSteel
      entities:
      - Table
    F:
      tile: FloorSteel
      roof: true
    C:
      entities:
      - Crowbar

- type: tileLayout
  id: SunriseTileLayoutTestEmpty
  rows: []
  legend: {}

- type: tileLayout
  id: SunriseTileLayoutTestRagged
  rows:
  - ""FF""
  - ""F""
  legend:
    F:
      tile: FloorSteel

- type: tileLayout
  id: SunriseTileLayoutTestUnknownSymbol
  rows:
  - ""FF""
  - ""FX""
  legend:
    F:
      tile: FloorSteel

- type: tileLayout
  id: SunriseTileLayoutTestDescribedSpace
  rows:
  - ""F ""
  legend:
    F:
      tile: FloorSteel
    "" "":
      tile: Plating
";

    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoofSystem _roof = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly TileLayoutSystem _layout = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task EveryCellGetsItsFloorRoofAndEntities()
    {
        var site = await CreateSite();

        await Server.WaitAssertion(() =>
        {
            var roof = SEntMan.EnsureComponent<RoofComponent>(site);
            var spawned = _layout.Place(site, Vector2i.Zero, SProtoMan.Index<TileLayoutPrototype>(Camp));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Draw(index => GetFloor(site, index) == "FloorSteel"), Is.EqualTo(new[]
                {
                    ".....",
                    ".#...",
                    ".###.",
                    ".....",
                }), "Floor");
                Assert.That(Draw(index => _roof.IsRooved((site.Owner, site.Comp, roof), index)), Is.EqualTo(new[]
                {
                    ".....",
                    ".....",
                    "..##.",
                    ".....",
                }), "Roof");
            }

            Assert.That(spawned, Has.Count.EqualTo(3));
            using (Assert.EnterMultipleScope())
            {
                AssertEntity(site, spawned[0], "Table", new Vector2(-0.5f, 0.5f), anchored: true);
                AssertEntity(site, spawned[1], "Crowbar", new Vector2(1.5f, 0.5f), anchored: false);
                AssertEntity(site, spawned[2], "Table", new Vector2(-0.5f, -0.5f), anchored: true);
            }
        });
    }

    [TestCase("WallSolid", -1, 0, false, Description = "На клетке постройки")]
    [TestCase("WallSolid", 0, 0, true, Description = "На клетке, которую постройка не трогает")]
    [TestCase("WallSolid", 2, 0, true, Description = "Вплотную к постройке")]
    [TestCase("CableApcExtension", 0, -1, true, Description = "Под полом")]
    [TestCase("MobMouse", -1, 0, false, Description = "Живое существо там, где встанет стол")]
    public async Task ObstacleOnTheSite(string obstacle, int x, int y, bool fits)
    {
        var site = await CreateSite();
        EntityUid uid = default;

        await Server.WaitPost(() =>
            uid = SSpawnAtPosition(obstacle, _map.GridTileToLocal(site.Owner, site.Comp, new Vector2i(x, y))));
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var layout = SProtoMan.Index<TileLayoutPrototype>(Camp);
            Assert.That(!_layout.TryFindObstacle(site, Vector2i.Zero, layout, out _), Is.EqualTo(fits));

            SDeleteNow(uid);
            Assert.That(_layout.TryFindObstacle(site, Vector2i.Zero, layout, out _), Is.False, "The obstacle is gone");
        });
    }

    [TestCase(1, 0, false, Description = "Под клеткой без своего пола")]
    [TestCase(0, -1, true, Description = "Под клеткой со своим полом")]
    [TestCase(0, 0, true, Description = "Под клеткой, которую постройка не трогает")]
    public async Task HoleUnderTheSite(int x, int y, bool fits)
    {
        var site = await CreateSite();

        await Server.WaitAssertion(() =>
        {
            _map.SetTile(site, new Vector2i(x, y), Tile.Empty);

            var layout = SProtoMan.Index<TileLayoutPrototype>(Camp);
            Assert.That(!_layout.TryFindObstacle(site, Vector2i.Zero, layout, out _), Is.EqualTo(fits));
        });
    }

    [TestCase(1, false, Description = "Накрывает крайнюю клетку")]
    [TestCase(2, true, Description = "Стоит вплотную")]
    public async Task OtherGridOverTheSite(int x, bool fits)
    {
        var site = await CreateSite();

        await Server.WaitAssertion(() =>
        {
            var other = _map.CreateGridEntity(SComp<TransformComponent>(site).MapID);
            _map.SetTile(other, Vector2i.Zero, new Tile(_tileDefs["Plating"].TileId));

            var position = Vector2.Transform(new Vector2(x, 0), _transform.GetWorldMatrix(site));
            _transform.SetLocalPositionRotation(other, position, SiteRotation);

            var layout = SProtoMan.Index<TileLayoutPrototype>(Camp);
            Assert.That(!_layout.TryFindObstacle(site, Vector2i.Zero, layout, out _), Is.EqualTo(fits));
        });
    }

    [TestCase("SunriseTileLayoutTestEmpty", "no cells")]
    [TestCase("SunriseTileLayoutTestRagged", "row 2 has 1 cells")]
    [TestCase("SunriseTileLayoutTestUnknownSymbol", "'X' in row 2")]
    [TestCase("SunriseTileLayoutTestDescribedSpace", "space")]
    [RunOnSide(Side.Server)]
    public void BrokenLayoutIsExplained(string id, string explanation)
    {
        Assert.That(_layout.IsValid(SProtoMan.Index<TileLayoutPrototype>(id), out var error), Is.False);
        Assert.That(error, Does.Contain(explanation));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void EveryLayoutIsValid()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var layout in SProtoMan.EnumeratePrototypes<TileLayoutPrototype>())
            {
                if (!Pair.IsTestPrototype(layout))
                    Assert.That(_layout.IsValid(layout, out var error), Is.True, $"{layout.ID}: {error}");
            }
        }
    }

    /// <summary>
    /// Площадка из обшивки с запасом места вокруг постройки. Стоит на карте криво, как любой прилетевший шаттл.
    /// </summary>
    private async Task<Entity<MapGridComponent>> CreateSite()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var plating = new Tile(_tileDefs["Plating"].TileId);
            var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
            for (var x = -4; x <= 4; x++)
            {
                for (var y = -4; y <= 4; y++)
                {
                    tiles.Add((new Vector2i(x, y), plating));
                }
            }

            _map.SetTiles(map.Grid, tiles);
            _transform.SetLocalPositionRotation(map.Grid, new Vector2(10.3f, -4.2f), SiteRotation);
        });

        return map.Grid;
    }

    private string GetFloor(Entity<MapGridComponent> grid, Vector2i index)
    {
        return _tileDefs[_map.GetTileRef(grid, index).Tile.TypeId].ID;
    }

    /// <summary>
    /// Клетки вокруг постройки строками сверху вниз, как в самом описании.
    /// </summary>
    private static List<string> Draw(Func<Vector2i, bool> isMarked)
    {
        var rows = new List<string>();
        for (var y = 1; y >= -2; y--)
        {
            var row = string.Empty;
            for (var x = -2; x <= 2; x++)
            {
                row += isMarked(new Vector2i(x, y)) ? '#' : '.';
            }

            rows.Add(row);
        }

        return rows;
    }

    private void AssertEntity(EntityUid grid, EntityUid uid, string prototype, Vector2 position, bool anchored)
    {
        var xform = SComp<TransformComponent>(uid);

        Assert.That(SComp<MetaDataComponent>(uid).EntityPrototype?.ID, Is.EqualTo(prototype));
        Assert.That(xform.GridUid, Is.EqualTo(grid), $"Grid of {prototype}");
        Assert.That(
            (xform.LocalPosition - position).Length(),
            Is.LessThan(0.01f),
            $"{prototype} stands at {xform.LocalPosition}");
        Assert.That(
            xform.LocalRotation.EqualsApprox(Angle.Zero),
            Is.True,
            $"{prototype} is turned by {xform.LocalRotation}");
        Assert.That(xform.Anchored, Is.EqualTo(anchored), $"Anchoring of {prototype}");
    }
}
