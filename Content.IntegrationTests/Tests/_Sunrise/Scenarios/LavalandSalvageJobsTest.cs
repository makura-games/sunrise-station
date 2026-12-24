#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Population;
using Content.Server.Cargo.Systems;
using Content.Server.Salvage.JobBoard;
using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared.EntityTable;
using Content.Shared.Mining.Components;
using Content.Shared.Tools.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Доска утилизаторов Лаваленда просит только то, что есть на планете, и проходится до последнего ранга.
/// </summary>
[TestOf(typeof(SalvageJobBoardSystem))]
public sealed class LavalandSalvageJobsTest : GameTest
{
    private const string Planet = "SunriseLavaland";

    private static readonly EntProtoId Station = "SunriseLavalandStation";
    private static readonly ProtoId<EntityTablePrototype> ChestLoot = "SunriseNecropolisChestTable";

    [SidedDependency(Side.Server)] private readonly CargoSystem _cargo = default!;
    [SidedDependency(Side.Server)] private readonly EntityTableSystem _entityTable = default!;
    [SidedDependency(Side.Server)] private readonly SalvageJobBoardSystem _board = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    [Description("Finishes every job of the board, rank by rank.")]
    public async Task PlanetGoodsReachTheLastRank()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var station = SEntity<SalvageJobsDataComponent>(SSpawn(Station));
            var goods = GetGoods().Select(item => SSpawnAtPosition(item, map.GridCoords)).ToArray();

            foreach (var rank in station.Comp.RankThresholds.Values)
            {
                // Без заданий доска сразу показала бы последний ранг, поэтому пустая группа тоже не пройдёт.
                Assert.That(_board.GetRank(station), Is.EqualTo(rank));

                foreach (var job in _board.GetAvailableJobs(station))
                {
                    foreach (var entry in SProtoMan.Index(job).Entries)
                    {
                        Assert.That(goods.Any(item => _cargo.IsValidBountyEntry(item, entry)),
                            $"{job} asks for {entry.Name}, which the planet does not have.");
                    }

                    Assert.That(_board.TryCompleteSalvageJob(station, job), Is.True);
                }
            }

            Assert.That(_board.GetRank(station), Is.EqualTo(station.Comp.MaxRank));
        });
    }

    /// <summary>
    /// Руда из породы, добыча с животных и содержимое сундуков некрополя.
    /// </summary>
    private HashSet<EntProtoId> GetGoods()
    {
        var factory = SEntMan.ComponentFactory;
        var profile = SProtoMan.Index<PlanetProfilePrototype>(Planet);
        var goods = _entityTable.ListSpawns(SProtoMan.Index(ChestLoot)).Select(item => item.spawn).ToHashSet();

        var veins = profile.Zones
            .SelectMany(zone => SProtoMan.Index(zone.Biome).Layers.OfType<BiomeVeinLayer>())
            .SelectMany(layer => layer.Veins);

        foreach (var vein in veins)
        {
            if (SProtoMan.Index(vein.Entity).TryComp<OreVeinComponent>(out var rock, factory) &&
                rock.CurrentOre is { } ore &&
                SProtoMan.Index(ore).OreEntity is { } item)
            {
                goods.Add(item);
            }
        }

        Assert.That(
            profile.Components.TryGetComponent<PlanetPopulationComponent>(factory, out var population),
            Is.True);
        var animals = population!.Zones.Values.SelectMany(zone => _entityTable.ListSpawns(SProtoMan.Index(zone.Table)));

        foreach (var (animal, _) in animals)
        {
            if (!SProtoMan.Index(animal).TryComp<ToolRefinableComponent>(out var carcass, factory))
                continue;

            foreach (var loot in carcass.RefineResult)
            {
                if (loot.PrototypeId is { } item)
                    goods.Add(item);
            }
        }

        return goods;
    }
}
