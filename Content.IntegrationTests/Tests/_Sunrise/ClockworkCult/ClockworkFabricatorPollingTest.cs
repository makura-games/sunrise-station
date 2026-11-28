using System.Linq;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkFabricatorPollingTest
{
    [Test]
    public async Task StartupWithoutMapInitRestoresSavedSlotsAndLinks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var fabricators = server.System<CogscarabFabricatorSystem>();
        var map = await pair.CreateTestMap();
        EntityUid fabricator = default;
        EntityUid scarab = default;
        EntityUid shell = default;
        TimeSpan reconciledAt = default;

        await server.WaitPost(() =>
        {
            fabricator = em.CreateEntityUninitialized("SunriseCogscarabFabricator", map.GridCoords);
            scarab = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            shell = em.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            var stale = em.SpawnEntity(null, map.GridCoords);
            em.DeleteEntity(stale);
            var dead = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            server.System<DamageableSystem>().TryChangeDamage(dead,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } },
                ignoreResistances: true, ignoreVariance: true);

            // Старые сохранения содержат список фабрикатора без обратных ссылок активных скарабеев.
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            comp.MaxActiveDrones = 4;
            comp.ProducedEntities.AddRange(new[] { scarab, shell, stale, dead });
            comp.NextProduction = timing.CurTime;
            reconciledAt = timing.CurTime;
            em.InitializeAndStartEntity(fabricator, doMapInit: false);
        });
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.EquivalentTo(new[] { scarab, shell }));
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).Fabricator, Is.EqualTo(fabricator));
            Assert.That(em.GetComponent<CogscarabShellComponent>(shell).Fabricator, Is.EqualTo(fabricator));
            Assert.That(comp.NextProduction, Is.EqualTo(reconciledAt + TimeSpan.FromSeconds(comp.ProductionInterval)));
        });

        await pair.RunTicksSync(2);
        await server.WaitPost(() =>
        {
            fabricators.ReconcileProducedEntities(fabricator);
            em.DeleteEntity(shell);
            server.System<DamageableSystem>().TryChangeDamage(scarab,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } },
                ignoreResistances: true, ignoreVariance: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.Empty);
            Assert.That(comp.NextProduction, Is.EqualTo(reconciledAt + TimeSpan.FromSeconds(comp.ProductionInterval)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FullFabricatorKeepsDeadlineUntilSlotIsReleased()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid fabricator = default;
        EntityUid shell = default;
        TimeSpan fullDeadline = default;

        await server.WaitPost(() =>
        {
            fabricator = entMan.SpawnEntity("SunriseCogscarabFabricator", map.GridCoords);
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            comp.MaxActiveDrones = 1;
            fullDeadline = comp.NextProduction = timing.CurTime;
            shell = entMan.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            entMan.GetComponent<CogscarabShellComponent>(shell).Fabricator = fabricator;
            comp.ProducedEntities.Add(shell);
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.EquivalentTo(new[] { shell }));
            Assert.That(comp.NextProduction, Is.EqualTo(fullDeadline));
        });

        TimeSpan releasedDeadline = default;
        TimeSpan releasedAt = default;
        await server.WaitPost(() =>
        {
            releasedAt = timing.CurTime;
            entMan.DeleteEntity(shell);
            releasedDeadline = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator).NextProduction;
        });
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.Empty);
            Assert.That(releasedDeadline, Is.EqualTo(releasedAt + TimeSpan.FromSeconds(comp.ProductionInterval)));
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.NextProduction, Is.EqualTo(releasedDeadline));
            Assert.That(comp.ProducedEntities, Is.Empty);
        });

        await server.WaitPost(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            comp.MaxActiveDrones = 2;
            var extraShell = entMan.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            entMan.GetComponent<CogscarabShellComponent>(extraShell).Fabricator = fabricator;
            comp.ProducedEntities.Add(extraShell);
            entMan.DeleteEntity(extraShell);
        });
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.NextProduction, Is.EqualTo(releasedDeadline));
            Assert.That(comp.ProducedEntities, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShellActivationPreservesSlotAndDeathRestartsProduction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid fabricator = default;
        EntityUid scarab = default;
        TimeSpan deadline = default;

        await server.WaitPost(() =>
        {
            fabricator = entMan.SpawnEntity("SunriseCogscarabFabricator", map.GridCoords);
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            comp.MaxActiveDrones = 1;
            deadline = comp.NextProduction;
            var shell = entMan.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            entMan.GetComponent<CogscarabShellComponent>(shell).Fabricator = fabricator;
            comp.ProducedEntities.Add(shell);
            var mind = server.System<SharedMindSystem>();
            var (mindUid, _) = mind.CreateMind(null, "Fabricator test");
            mind.TransferTo(mindUid, shell, ghostCheckOverride: true);
            scarab = comp.ProducedEntities.Single();
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(entMan.HasComponent<CogscarabComponent>(scarab), Is.True);
            Assert.That(comp.ProducedEntities, Is.EquivalentTo(new[] { scarab }));
            Assert.That(comp.NextProduction, Is.EqualTo(deadline));
        });
        TimeSpan releasedAt = default;
        await server.WaitPost(() =>
        {
            releasedAt = timing.CurTime;
            server.System<DamageableSystem>().TryChangeDamage(scarab,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } },
                ignoreResistances: true, ignoreVariance: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.Empty);
            Assert.That(comp.NextProduction, Is.EqualTo(releasedAt + TimeSpan.FromSeconds(comp.ProductionInterval)));
        });
        await pair.CleanReturnAsync();
    }
}
