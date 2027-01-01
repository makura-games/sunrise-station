using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Performance;

/// <summary>
/// Системы не работают вхолостую, но сразу отвечают на изменения.
/// </summary>
public sealed class IdleAtmosFluidsTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> Water = "Water";

    /// <summary>
    /// Считает пакеты газа, дошедшие до клиента.
    /// </summary>
    public sealed partial class GasOverlayCounterSystem : EntitySystem
    {
        public int Packets;

        public override void Initialize()
        {
            SubscribeNetworkEvent<SharedGasTileOverlaySystem.GasOverlayUpdateEvent>(_ => Packets++);
        }
    }

    [Test]
    public async Task GasOverlayIsSentOnlyWhenChanged()
    {
        // Пакеты газа отправляются только с PVS, а в тестах он выключен.
        await OverrideCVar(Side.Server, CVars.NetPVS, true);
        var map = await Pair.CreateTestMap();
        var counter = Client.System<GasOverlayCounterSystem>();

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
            SEntMan.EnsureComponent<GasTileOverlayComponent>(map.Grid);
            var observer = SEntMan.SpawnEntity(null, map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, observer);
        });
        await Pair.RunSeconds(3);
        counter.Packets = 0;
        await Pair.RunSeconds(3);
        Assert.That(counter.Packets, Is.Zero, "Без изменений пакетов быть не должно.");

        await Server.WaitPost(() =>
        {
            var air = Server.System<AtmosphereSystem>().GetTileMixture(map.Grid.Owner, null, Vector2i.Zero, true);
            Assert.That(air, Is.Not.Null);
            air!.AdjustMoles(Gas.Plasma, 100);
            Server.System<GasTileOverlaySystem>().Invalidate(map.Grid.Owner, Vector2i.Zero);
        });
        await Pair.RunSeconds(2);
        Assert.That(counter.Packets, Is.GreaterThan(0), "Изменение газа должно дойти до клиента.");
    }

    [Test]
    public async Task EvaporationStopsAndResumes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid puddle = default;

        await Server.WaitAssertion(() =>
        {
            var solution = new Solution("Blood", FixedPoint2.New(10));
            // Доля воды мала, поэтому часть её никогда не испарится из-за округления.
            solution.AddReagent(Water, FixedPoint2.New(0.2f));
            Assert.That(Server.System<PuddleSystem>().TrySpillAt(map.Tile, solution, out puddle), Is.True);
            Assert.That(SEntMan.HasComponent<EvaporationComponent>(puddle), Is.True);
        });

        await Pair.RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EvaporationComponent>(puddle), Is.False);

            var comp = SEntMan.GetComponent<PuddleComponent>(puddle);
            var solutions = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(puddle, comp.SolutionName, out var soln), Is.True);
            solutions.AddSolution(soln!.Value, new Solution("Water", FixedPoint2.New(5)));
            Assert.That(SEntMan.HasComponent<EvaporationComponent>(puddle), Is.True);
        });
    }

    [Test]
    public async Task ExtinguishClearsFireAlert()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            var flammable = SEntMan.GetComponent<FlammableComponent>(human);
            var system = Server.System<FlammableSystem>();
            // Без воздуха огонь гаснет сам на первом же обновлении, поэтому показываем иконку вручную.
            system.SetFireStacks(human, 2, flammable, true);
            Server.System<AlertsSystem>().ShowAlert(human, flammable.FireAlert);
            Assert.That(flammable.OnFire, Is.True);
            Assert.That(Server.System<AlertsSystem>().IsShowingAlert(human, flammable.FireAlert), Is.True);

            system.TryExtinguish((human, flammable));
            Assert.That(flammable.OnFire, Is.False);
            Assert.That(Server.System<AlertsSystem>().IsShowingAlert(human, flammable.FireAlert), Is.False);
        });
    }
}
