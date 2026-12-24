#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Shelters;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Shelters;

/// <summary>
/// Капсула с постройкой: что не даёт ей раскрыться, когда она передумывает и куда деваются вещи из-под стен.
/// </summary>
[TestOf(typeof(LayoutCapsuleSystem))]
public sealed class LayoutCapsuleTest : SurfaceFixture
{
    private const string Capsule = "SunriseLayoutCapsuleTestCapsule";
    private const string Mark = "SunriseLayoutCapsuleTestMark";
    private const string Admin = "SunriseLayoutCapsuleTestAdmin";
    private const string HutWall = "WallShuttle";
    private const int HutWalls = 7;

    private const string Wall = "WallSolid";
    private const string Crate = "CrateGenericSteel";
    private const string Blood = "PuddleBlood";
    private const string Item = "Crowbar";

    // Владелец стоит в середине, снизу от него порог.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: tileLayout
  id: SunriseLayoutCapsuleTestHut
  rows:
  - ""###""
  - ""#.#""
  - ""#.#""
  legend:
    ""#"":
      tile: Plating
      entities:
      - {HutWall}
    ""."":
      tile: Plating

- type: entity
  id: {Mark}

- type: entity
  parent: BaseItem
  id: {Capsule}
  components:
  - type: LayoutCapsule
    layout: SunriseLayoutCapsuleTestHut
    delay: 1
    warningEffect: {Mark}

- type: entity
  parent: {Player}
  id: {Admin}
  components:
  - type: Tag
    tags:
    - InstantDoAfters
";

    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;

    [TestCase(Wall, 1, 0, false, Description = "Там, где встанет стена")]
    [TestCase(Wall, 0, -1, false, Description = "На пороге")]
    [TestCase(Wall, 2, 0, true, Description = "Вплотную к постройке")]
    [TestCase(Crate, 1, 0, false, Description = "Стена заперла бы ящик в себе")]
    [TestCase(Crate, 0, -1, true, Description = "Ящик останется на пороге")]
    [TestCase(Blood, 1, 0, true, Description = "Лужа там, где встанет стена")]
    [TestCase(Blood, 0, 0, true, Description = "Лужа под ногами раненого")]
    [TestCase(Mob, 1, 0, false, Description = "Стена встала бы на того, кто здесь стоит")]
    [TestCase(Mob, 0, -1, true, Description = "Этому постройка не помешает")]
    public async Task ObstacleOnTheSite(string obstacle, int x, int y, bool fits)
    {
        await SpawnAtPosition(obstacle, At(x, y));
        var (_, capsule) = await UseCapsule(At(0, 0));

        await Server.WaitAssertion(() =>
            Assert.That(Find(Mark), Has.Count.EqualTo(fits ? HutWalls : 0), "Only future walls must be marked"));

        await RunServer(1.2f);
        await AssertHut(capsule, fits);
    }

    [TestCase(1, false, Description = "Накрывает будущую стену")]
    [TestCase(2, true, Description = "Стоит вплотную")]
    public async Task HullOnTheSite(int x, bool fits)
    {
        await Server.WaitPost(() => LandShuttle(x, 0));
        var (_, capsule) = await UseCapsule(At(0, 0));

        await RunServer(1.2f);
        await AssertHut(capsule, fits);
    }

    [Test]
    public async Task HullIsNotGround()
    {
        await Server.WaitPost(() => LandShuttle(0, 0));
        var (_, capsule) = await UseCapsule(new EntityCoordinates(Shuttle, Vector2Helpers.Half));

        await RunServer(1.2f);
        await AssertHut(capsule, false);
    }

    [Test]
    public async Task SiteIsCheckedAgainBeforeBuilding()
    {
        var (owner, capsule) = await UseCapsule(At(0, 0));
        var passerby = await SpawnAtPosition(Mob, At(1, 0));

        await RunServer(1.2f);
        await AssertHut(capsule, false);

        await Server.WaitPost(() =>
        {
            MoveTo(passerby, 3, 0);
            _interaction.UseInHandInteraction(owner, capsule);
        });

        await RunServer(1.2f);
        await AssertHut(capsule, true);
    }

    [Test]
    public async Task DroppedCapsuleStaysFolded()
    {
        var (owner, capsule) = await UseCapsule(At(0, 0));
        await Server.WaitAssertion(() => Assert.That(_hands.TryDrop(owner, capsule), Is.True));

        await RunServer(1.2f);
        await AssertHut(capsule, false);
    }

    [Test]
    public async Task ItemsAreNotLostInTheWalls()
    {
        var swept = await SpawnAtPosition(Item, At(1, 1));
        var untouched = await SpawnAtPosition(Item, At(0, -1));
        var (_, capsule) = await UseCapsule(At(0, 0));

        await RunServer(1.2f);
        await AssertHut(capsule, true);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetTile(swept), Is.EqualTo(Vector2i.Zero));
            Assert.That(GetTile(untouched), Is.EqualTo(new Vector2i(0, -1)));
        });
    }

    [Test]
    public async Task InstantUseBuildsAroundTheOwner()
    {
        var site = new Vector2i(5, 4);
        var (_, capsule) = await UseCapsule(At(site.X, site.Y), Admin);

        await RunServer(1.2f);
        await AssertHut(capsule, true);

        await Server.WaitAssertion(() =>
        {
            foreach (var wall in Find(HutWall))
            {
                var offset = GetTile(wall) - site;
                var distance = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
                Assert.That(distance, Is.EqualTo(1), "The hut must stand around its owner");
            }
        });
    }

    private async Task<(EntityUid Owner, EntityUid Capsule)> UseCapsule(
        EntityCoordinates coordinates,
        string user = Player)
    {
        var owner = await SpawnAtPosition(user, coordinates);
        var capsule = await SpawnAtPosition(Capsule, coordinates);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(owner, capsule), Is.True);
            _interaction.UseInHandInteraction(owner, capsule);
        });

        return (owner, capsule);
    }

    private async Task AssertHut(EntityUid capsule, bool built)
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find(HutWall), Has.Count.EqualTo(built ? HutWalls : 0));
                Assert.That(SEntMan.Deleted(capsule), Is.EqualTo(built), "Only an opened capsule is spent");
                Assert.That(Find(Mark), Is.Empty, "The marks must not outlive the preparation");
            }
        });
    }
}
