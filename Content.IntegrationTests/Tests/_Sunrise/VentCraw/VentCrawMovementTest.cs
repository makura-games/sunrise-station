using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared.Atmos;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.VentCraw;

public sealed class VentCrawMovementTest : VentCrawTest
{
    [TestCase(30)]
    [TestCase(60)]
    public async Task TwentySegmentsTakeThreeSecondsForBothPassengers(int rate)
    {
        await OverrideCVar(Side.Server, CVars.NetTickrate, rate);
        await Pair.CreateTestMap();
        var line = new EntityUid[21];
        var holders = new EntityUid[2];
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < line.Length; i++)
                line[i] = Pipe(i == 0 ? "GasVentPump" : "GasPipeStraight", 0, -i);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < holders.Length; i++)
            {
                holders[i] = Enter(line[0], Crawler(line[0]));
                Move(holders[i], Direction.South);
            }
        });

        await Pair.RunTicksSync(3 * rate - 1);
        await Server.WaitAssertion(() =>
        {
            foreach (var holder in holders)
            {
                Assert.That(Holder(holder).CurrentTube, Is.EqualTo(line[19]));
                Assert.That(Holder(holder).NextTube, Is.EqualTo(line[20]));
            }
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            foreach (var holder in holders)
            {
                Assert.That(Holder(holder).CurrentTube, Is.EqualTo(line[20]));
                Assert.That(SEntMan.GetComponent<TransformComponent>(holder).ParentUid, Is.EqualTo(TestMap!.Grid.Owner));
            }
        });
    }

    [TestCase(0.05f, false, false)]
    [TestCase(0.25f, false, true)]
    [TestCase(0.05f, true, true)]
    public async Task TurnRequiresHeldKeyOrRecentPress(float delay, bool hold, bool turns)
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, north = default, east = default, holder = default;
        await Server.WaitPost(() =>
        {
            Server.System<SharedTransformSystem>().SetLocalRotation(TestMap!.Grid.Owner, Angle.FromDegrees(90));
            entry = Pipe("GasVentPump", 0, 0, 90);
            Pipe("GasPipeStraight", 1, 0, 90);
            Pipe("GasPipeStraight", 2, 0, 90);
            Pipe("GasPipeTJunction", 3, 0, 180);
            north = Pipe("GasPipeStraight", 3, 1);
            east = Pipe("GasPipeStraight", 4, 0, 90);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            holder = Enter(entry, Crawler(entry));
            Move(holder, Direction.East);
        });
        await Pair.RunSeconds(delay);
        await Server.WaitPost(() =>
        {
            Move(holder, Direction.North);
            if (!hold)
                Move(holder, Direction.North, false);
        });
        await Pair.RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Holder(holder).CurrentTube, Is.EqualTo(turns ? north : east));
            Assert.That(Holder(holder).Turn, Is.EqualTo(PipeDirection.None));
        });
    }

    [Test]
    public async Task SingleKeyStopsAtBendAndSecondKeyTurns()
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, first = default, bend = default, cross = default, holder = default;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPump", 0, 0);
            first = Pipe("GasPipeBend", 0, -1, 180);
            bend = Pipe("GasPipeBend", 1, -1);
            cross = Pipe("GasPipeFourway", 1, -2);
            Pipe("GasPipeStraight", 1, -3);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            holder = Enter(entry, Crawler(entry));
            Move(holder, Direction.South);
        });
        await Pair.RunSeconds(0.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Holder(holder).CurrentTube, Is.EqualTo(first));
            Assert.That(Holder(holder).NextTube, Is.Null);
        });
        await Server.WaitPost(() => Move(holder, Direction.East));
        await Pair.RunSeconds(0.2f);
        await Server.WaitPost(() =>
        {
            Move(holder, Direction.South, false);
            Move(holder, Direction.East, false);
        });
        await Pair.RunSeconds(0.25f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Holder(holder).CurrentTube, Is.EqualTo(cross));
            Assert.That(Holder(holder).NextTube, Is.Null);
        });
        await Server.WaitPost(() => Move(holder, Direction.North));
        await Pair.RunSeconds(0.2f);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).CurrentTube, Is.EqualTo(bend)));
    }

    [Test]
    public async Task WalkAloneDoesNotMoveAndInstantTraversalIsBounded()
    {
        await Pair.CreateTestMap();
        var line = new EntityUid[21];
        EntityUid holder = default;
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < line.Length; i++)
                line[i] = Pipe(i == 0 ? "GasVentPump" : "GasPipeStraight", 0, -i);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            holder = Enter(line[0], Crawler(line[0]));
            Holder(holder).Speed = 0;
            var input = SEntMan.GetComponent<InputMoverComponent>(holder);
            Server.System<SharedMoverController>().SetSprinting((holder, input), 0, true);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).CurrentTube, Is.EqualTo(line[0])));
        await Server.WaitPost(() => Move(holder, Direction.South));
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).CurrentTube, Is.EqualTo(line[16])));
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).CurrentTube, Is.EqualTo(line[20])));
    }

    [TestCase(PipeDirection.NWBend, PipeDirection.East, PipeDirection.None, PipeDirection.None)]
    [TestCase(PipeDirection.NWBend, PipeDirection.NEBend, PipeDirection.None, PipeDirection.North)]
    [TestCase(PipeDirection.Fourway, PipeDirection.NEBend, PipeDirection.None, PipeDirection.North)]
    [TestCase(PipeDirection.Fourway, PipeDirection.East, PipeDirection.North, PipeDirection.North)]
    [TestCase(PipeDirection.Fourway, PipeDirection.Lateral, PipeDirection.West, PipeDirection.West)]
    [TestCase(PipeDirection.Fourway, PipeDirection.East, PipeDirection.None, PipeDirection.East)]
    [TestCase(PipeDirection.Fourway, PipeDirection.None, PipeDirection.None, PipeDirection.None)]
    public void TurnPriority(PipeDirection links, PipeDirection held, PipeDirection turn, PipeDirection expected)
    {
        Assert.That(SharedVentTubeSystem.SelectDirection(links, PipeDirection.East, held, turn), Is.EqualTo(expected));
    }
}
