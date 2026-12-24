using System.Linq;
using Content.Shared._Sunrise.Parallax;
using Robust.Shared.Console;

namespace Content.IntegrationTests.Tests._Sunrise.Parallax;

[TestFixture]
public sealed class SkyEffectTest
{
    [Test]
    public async Task RestartCometWithZeroTimer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var console = server.ResolveDependency<IConsoleHost>();
        var map = await pair.CreateTestMap();
        var command = $"skyeffectadd {map.MapId}";

        await server.WaitAssertion(() =>
        {
            console.ExecuteCommand($"{command} SunriseSkyComet 0");
            var effects = server.EntMan.GetComponent<SkyEffectsComponent>(map.MapUid).Effects;
            var first = effects.Single();
            Assert.That(first.End - first.Start, Is.EqualTo(TimeSpan.FromSeconds(150)));

            console.ExecuteCommand($"{command} SunriseSkySupernova 0");
            console.ExecuteCommand($"{command} SunriseSkyShips");
            console.ExecuteCommand($"{command} SunriseSkyComet 30");

            var comet = effects.Single(entry => entry.Effect == "SunriseSkyComet");
            var ships = effects.Single(entry => entry.Effect == "SunriseSkyShips");
            var nova = effects.Single(entry => entry.Effect == "SunriseSkySupernova");
            Assert.That(comet.Id, Is.Not.EqualTo(first.Id));
            Assert.That(comet.End - comet.Start, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(ships.End - ships.Start, Is.EqualTo(TimeSpan.FromSeconds(100)));
            Assert.That(nova.End, Is.Null);
        });

        await pair.CleanReturnAsync();
    }
}
