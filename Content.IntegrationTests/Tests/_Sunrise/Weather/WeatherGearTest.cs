#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Weather;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Насколько разная одежда спасает от пепельной бури.
/// </summary>
[TestOf(typeof(WeatherProtectionComponent))]
public sealed class WeatherGearTest : GameTest
{
    private static readonly EntProtoId AshStorm = "SunriseWeatherAshStorm";

    // Из шкафчика, купленное или сделанное своими руками, самое дорогое и пожарное, которое ради бури и надевают
    private static readonly EntProtoId[][] Tiers =
    [
        [
            "ClothingMaskGasExplorer",
            "ClothingNeckCloakGoliathCloak",
            "ClothingOuterHardsuitSpaceHazard",
            "ClothingOuterHardsuitSpatio",
        ],
        [
            "ClothingOuterHardsuitGoliath",
            "ClothingOuterHardsuitMining",
            "ClothingOuterHardsuitSalvage",
            "ClothingOuterHardsuitSalvageGoliath",
        ],
        ["ClothingOuterHardsuitAdvancedMining", "ClothingOuterHardsuitMaxim"],
        ["ClothingOuterSuitFire", "ClothingOuterSuitAtmosFire"],
    ];

    [SidedDependency(Side.Server)] private readonly WeatherProtectionSystem _protection = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task BetterGearLetsLessThrough()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var previous = 1f;
            foreach (var tier in Tiers)
            {
                var coefficients = tier
                    .Select(item => _protection.GetCoefficient(SSpawnAtPosition(item, map.GridCoords), AshStorm))
                    .ToArray();

                Assert.That(coefficients, Is.All.LessThan(previous), string.Join(", ", tier));
                previous = coefficients.Min();
            }
        });
    }
}
