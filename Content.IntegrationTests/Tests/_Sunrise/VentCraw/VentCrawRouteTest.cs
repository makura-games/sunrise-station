using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NodeContainer;
using Content.Shared.Tools.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Sunrise.VentCraw;

public sealed class VentCrawRouteTest : VentCrawTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task ParallelLayersAndManifold(bool reverse)
    {
        await Pair.CreateTestMap();
        var suffixes = new[] { "", "Alt1", "Alt2" };
        var entries = new EntityUid[3];
        var first = new EntityUid[3];
        var last = new EntityUid[3];
        var holders = new EntityUid[3];
        EntityUid manifold = default;
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                var j = reverse ? 2 - i : i;
                entries[j] = Pipe("GasVentPump" + suffixes[j], 0, 0);
                first[j] = Pipe("GasPipeStraight" + suffixes[j], 0, -1);
                if (i == 0)
                    manifold = Pipe("GasPipeManifold", 0, -2);
                last[j] = Pipe("GasPipeStraight" + suffixes[j], 0, -3);
            }
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                holders[i] = Enter(entries[i], Crawler(entries[i]));
                Move(holders[i], Direction.South);
            }
        });
        await Pair.RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.That(Holder(holders[i]).CurrentTube, Is.EqualTo(first[i]));
                Assert.That(Holder(holders[i]).NextTube, Is.EqualTo(manifold));
            }
        });
        await Pair.RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.That(Holder(holders[i]).CurrentTube, Is.EqualTo(last[i]));
                Assert.That(Holder(holders[i]).Layer, Is.EqualTo((AtmosPipeLayer) i));
            }
        });
    }

    [Test]
    public async Task ManifoldCanChangeLayerAndBreathingUsesTheInlet()
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, manifold = default, user = default, holder = default, target = default;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPumpAlt2", 0, 0);
            manifold = Pipe("GasPipeManifold", 0, -1);
            target = Pipe("GasPipeStraightAlt1", 0, -2);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            user = Crawler(entry);
            holder = Enter(entry, user);
            Move(holder, Direction.South);
        });
        await Pair.RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Holder(holder).CurrentTube, Is.EqualTo(manifold));
            Assert.That(Holder(holder).Layer, Is.EqualTo(AtmosPipeLayer.Tertiary));
            Assert.That(Holder(holder).NextLayer, Is.EqualTo(AtmosPipeLayer.Secondary));
            var port = (PipeNode) SEntMan.GetComponent<NodeContainerComponent>(manifold).Nodes["north2"];
            AssertBreathing(user, port);
        });
        await Pair.RunSeconds(0.2f);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).CurrentTube, Is.EqualTo(target)));
    }

    [Test]
    public async Task PumpUsesItsSouthPortAndRegulatorBlocksPassage()
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, pump = default, user = default, holder = default;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPump", 0, 0, 180);
            pump = Pipe("GasPressurePump", 0, 1);
            Pipe("GasPressureRegulator", 0, 2);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            user = Crawler(entry);
            holder = Enter(entry, user);
            Move(holder, Direction.North);
        });
        await Pair.RunSeconds(0.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Holder(holder).CurrentTube, Is.EqualTo(pump));
            Assert.That(Holder(holder).NextTube, Is.Null);
            var nodes = SEntMan.GetComponent<NodeContainerComponent>(pump).Nodes;
            var outlet = (PipeNode) nodes["outlet"];
            Assert.That(outlet.Air, Is.Not.SameAs(((PipeNode) nodes["inlet"]).Air));
            AssertBreathing(user, outlet);
        });
    }

    [TestCase("delete")]
    [TestCase("rotate")]
    [TestCase("layer")]
    public async Task LostTargetStopsAtLastTube(string change)
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, target = default, holder = default, user = default;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPump", 0, 0);
            target = Pipe("GasPipeStraight", 0, -1);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            user = Crawler(entry);
            holder = Enter(entry, user);
            Move(holder, Direction.South);
        });
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).NextTube, Is.EqualTo(target)));
        await Server.WaitPost(() =>
        {
            switch (change)
            {
                case "delete":
                    SEntMan.DeleteEntity(target);
                    break;
                case "rotate":
                    Server.System<SharedTransformSystem>().SetLocalRotation(target, Angle.FromDegrees(90));
                    break;
                case "layer":
                    Server.System<SharedAtmosPipeLayersSystem>().SetPipeLayer(
                        (target, SEntMan.GetComponent<AtmosPipeLayersComponent>(target)), AtmosPipeLayer.Secondary);
                    break;
            }
        });
        await Pair.RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Holder(holder).CurrentTube, Is.EqualTo(entry));
            Assert.That(Holder(holder).NextTube, Is.Null);
            Assert.That(SEntMan.GetComponent<TransformComponent>(holder).Coordinates,
                Is.EqualTo(SEntMan.GetComponent<TransformComponent>(entry).Coordinates));
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(entry));
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => AssertDetached(user, holder));
    }

    [TestCase("holder")]
    [TestCase("component")]
    [TestCase("death")]
    public async Task EmergencyExitRestoresPassenger(string reason)
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, user = default, holder = default;
        await Server.WaitPost(() => entry = Pipe("GasVentPump", 0, 0));
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            user = Crawler(entry);
            holder = Enter(entry, user);
            switch (reason)
            {
                case "holder":
                    SEntMan.DeleteEntity(holder);
                    break;
                case "component":
                    SEntMan.RemoveComponent<VentCrawHolderComponent>(holder);
                    break;
                case "death":
                    Server.System<MobStateSystem>().ChangeMobState(user, MobState.Dead);
                    break;
            }
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => AssertDetached(user, holder));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlyOpenVentEjectsAtDestination(bool welded)
    {
        await Pair.CreateTestMap();
        EntityUid entry = default, exit = default, user = default, holder = default;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPump", 0, 0);
            Pipe("GasPipeStraight", 0, -1);
            exit = Pipe("GasVentPump", 0, -2, 180);
            SEntMan.GetComponent<WeldableComponent>(exit).IsWelded = welded;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitPost(() =>
        {
            user = Crawler(entry);
            holder = Enter(entry, user);
            Move(holder, Direction.South);
        });
        await Pair.RunSeconds(0.4f);
        await Server.WaitAssertion(() =>
        {
            if (welded)
                Assert.That(Holder(holder).CurrentTube, Is.EqualTo(exit));
            else
                AssertDetached(user, holder);

            var passenger = SEntMan.GetComponent<TransformComponent>(user);
            var position = Server.System<SharedTransformSystem>().GetWorldPosition(passenger);
            Assert.That(position, Is.EqualTo(SEntMan.GetComponent<TransformComponent>(exit).LocalPosition));
        });
    }

    private void AssertBreathing(EntityUid user, PipeNode port)
    {
        var inhale = new InhaleLocationEvent(null, SEntMan.GetComponent<RespiratorComponent>(user));
        var exhale = new ExhaleLocationEvent();
        var exposure = new AtmosExposedGetAirEvent((user, SEntMan.GetComponent<TransformComponent>(user)));
        SEntMan.EventBus.RaiseLocalEvent(user, ref inhale);
        SEntMan.EventBus.RaiseLocalEvent(user, ref exhale);
        SEntMan.EventBus.RaiseLocalEvent(user, ref exposure);
        Assert.That(inhale.Gas, Is.SameAs(port.Air));
        Assert.That(exhale.Gas, Is.SameAs(port.Air));
        Assert.That(exposure.Gas, Is.SameAs(port.Air));
    }

    private void AssertDetached(EntityUid user, EntityUid holder)
    {
        Assert.That(SEntMan.EntityExists(user));
        Assert.That(SEntMan.HasComponent<BeingVentCrawComponent>(user), Is.False);
        Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(user), Is.False);
        Assert.That(SEntMan.GetComponent<PhysicsComponent>(user).CanCollide);
        Assert.That(SEntMan.EntityExists(holder), Is.False);
    }
}
