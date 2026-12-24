#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Station;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Station;

/// <summary>
/// Где на готовой карте встаёт сущность, которой на ней не хватает.
/// Карты такие же, как в лобби: на паузе и без инициализации.
/// </summary>
[TestOf(typeof(StationRequiredEntitiesSystem))]
public sealed class StationRequiredEntitiesTest : StationFixture
{
    private const string Station = "SunriseRequiredEntitiesTestStation";
    private const string Board = "SunriseRequiredEntitiesTestBoard";
    private const string Landmark = "SunriseRequiredEntitiesTestLandmark";
    private const string Wall = "WallSolid";

    private static readonly Vector2i Middle = new(2, 2);

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationRequiredEntities
    landmarks:
      {Board}: {Landmark}

- type: entity
  id: {Board}
  parent: BaseStructure

- type: entity
  id: {Landmark}
  parent: BaseStructure
";

    [TestCase(0)]
    [TestCase(90)]
    [RunOnSide(Side.Server)]
    [Description("The missing entity stands beside the landmark, faces the same way and leaves the front of it free.")]
    public void MissingEntityStandsBesideLandmark(int degrees)
    {
        var rotation = Angle.FromDegrees(degrees);
        var hull = CreateHull(inLobby: true);
        Place(hull, Landmark, Middle, rotation);
        CreateStation(Station, hull);

        var board = FindBoards(hull).Single();
        var front = rotation.GetCardinalDir().ToIntVec();
        var side = new Vector2i(-front.Y, front.X);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TileOf(board) - Middle, Is.AnyOf(side, -side));
            Assert.That(
                SComp<TransformComponent>(board).LocalRotation.GetCardinalDir(),
                Is.EqualTo(rotation.GetCardinalDir()));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("With both sides taken the entity goes behind the landmark, not in front of it.")]
    public void BlockedSidesSendEntityBehind()
    {
        var hull = CreateHull(inLobby: true);
        Place(hull, Landmark, Middle);
        Place(hull, Wall, Middle + Vector2i.Left);
        Place(hull, Wall, Middle + Vector2i.Right);
        CreateStation(Station, hull);

        Assert.That(TileOf(FindBoards(hull).Single()), Is.EqualTo(Middle + Vector2i.Up));
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A landmark with no room around it gives way to the next one.")]
    public void CrampedLandmarkIsSkipped()
    {
        Vector2i corner = (0, 4);
        Vector2i open = (3, 2);

        var hull = CreateHull(inLobby: true);
        Place(hull, Landmark, corner);
        Place(hull, Wall, corner + Vector2i.Right);
        Place(hull, Landmark, open);
        CreateStation(Station, hull);

        Assert.That((TileOf(FindBoards(hull).Single()) - open).LengthSquared, Is.EqualTo(1f));
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A map that already has the entity gets no second one.")]
    public void PresentEntityIsNotDoubled()
    {
        var hull = CreateHull(inLobby: true);
        Place(hull, Landmark, Middle);
        var board = Place(hull, Board, (0, 0));
        CreateStation(Station, hull);

        Assert.That(FindBoards(hull), Is.EqualTo(new[] { board }));
    }

    private List<EntityUid> FindBoards(EntityUid hull)
    {
        var boards = new List<EntityUid>();
        var children = SComp<TransformComponent>(hull).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (SComp<MetaDataComponent>(child).EntityPrototype?.ID == Board)
                boards.Add(child);
        }

        return boards;
    }
}
