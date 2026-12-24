#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Weather;
using Content.Shared._Sunrise.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Что и когда показывает погодный приёмник.
/// </summary>
[TestOf(typeof(WeatherRadioSystem))]
public sealed class WeatherRadioTest : GameTest
{
    private const string Radio = "SunriseWeatherRadioTestRadio";
    private const string Schedule = "SunriseWeatherRadioTestSchedule";

    // Буря начинается на пятой секунде, а всем о ней сообщают только на четвёртой
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: SunriseStormRadio
  id: {Radio}
  components:
  - type: WeatherRadio
    warningTime: 3

- type: entity
  parent: WeatherAshfallHeavy
  id: SunriseWeatherRadioTestStorm
  components:
  - type: WeatherHazard
    effects: []

- type: entity
  id: {Schedule}
  components:
  - type: WeatherSchedule
    firstDelay: {{ min: 4, max: 4 }}
    interval: {{ min: 100, max: 100 }}
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 1
      active:
        weather: SunriseWeatherRadioTestStorm
        duration: {{ min: 2, max: 2 }}
";

    [SidedDependency(Side.Server)] private readonly WeatherScheduleSystem _schedule = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task WarnsEarlierThanEverybodyIsTold()
    {
        var map = await Pair.CreateTestMap();
        var radio = await SpawnAtPosition(Radio, map.GridCoords);

        await Server.WaitRunTicks(Pair.SecondsToTicks(1.1f));
        Assert.That(
            SComp<WeatherRadioComponent>(radio).Forecast,
            Is.EqualTo(WeatherForecast.Silent),
            "There is no weather here");

        await Server.WaitPost(() =>
            SEntMan.AddComponents(map.MapUid, SProtoMan.Index<EntityPrototype>(Schedule), removeExisting: false));

        await RunUntil(radio, WeatherForecast.Calm);
        await RunUntil(radio, WeatherForecast.Warning);
        Assert.That(_schedule.GetStage(map.MapUid), Is.EqualTo(WeatherStage.Calm), "Everybody has already been told");

        // Экран обновляется раз в секунду
        var warned = SGameTiming.CurTime;
        await RunUntil(radio, WeatherForecast.Storm);
        Assert.That((SGameTiming.CurTime - warned).TotalSeconds, Is.EqualTo(3).Within(1.1));

        await RunUntil(radio, WeatherForecast.Calm);
    }

    private async Task RunUntil(EntityUid radio, WeatherForecast forecast)
    {
        await PoolManager.WaitUntil(
            Server,
            () => SComp<WeatherRadioComponent>(radio).Forecast == forecast,
            Pair.SecondsToTicks(5));
    }
}
