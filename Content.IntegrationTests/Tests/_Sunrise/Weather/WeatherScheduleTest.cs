#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.Weather;
using Content.Server.GameTicking;
using Content.Server.Weather;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weather;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Порядок, сроки и прогноз стадий погоды.
/// </summary>
[TestOf(typeof(WeatherScheduleSystem))]
public sealed class WeatherScheduleTest : GameTest
{
    private sealed class StageListenerSystem : TestListenerSystem<WeatherStageChangedEvent>;

    private static readonly EntProtoId Human = "MobHuman";
    private const string Storm = "SunriseWeatherScheduleTestStorm";
    private const string StormSchedule = "SunriseWeatherScheduleTestStormSchedule";
    private const string HarmlessSchedule = "SunriseWeatherScheduleTestHarmlessSchedule";
    private const string EscalatingSchedule = "SunriseWeatherScheduleTestEscalatingSchedule";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: WeatherAshfallHeavy
  id: SunriseWeatherScheduleTestStorm
  components:
  - type: WeatherHazard
    effects: []

- type: entity
  id: SunriseWeatherScheduleTestStormSchedule
  components:
  - type: WeatherSchedule
    firstDelay: { min: 5, max: 5 }
    interval: { min: 20, max: 20 }
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 20
        message: sunrise-weather-ash-storm-warning
      active:
        weather: SunriseWeatherScheduleTestStorm
        duration: { min: 20, max: 20 }
      ending:
        weather: WeatherAshfallLight
        duration: 30

- type: entity
  id: SunriseWeatherScheduleTestHarmlessSchedule
  components:
  - type: WeatherSchedule
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 20
      active:
        weather: WeatherAshfall
        duration: { min: 30, max: 30 }

- type: entity
  id: SunriseWeatherScheduleTestEscalatingSchedule
  components:
  - type: WeatherSchedule
    interval: { min: 40, max: 40 }
    escalation: { intervalMultiplier: 0.5, durationMultiplier: 2 }
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 1
      active:
        weather: WeatherAshfall
        duration: { min: 20, max: 20 }
";

    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Server)] private readonly GameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly StageListenerSystem _stages = default!;
    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _statusEffects = default!;
    [SidedDependency(Side.Server)] private readonly WeatherScheduleSystem _schedule = default!;
    [SidedDependency(Side.Server)] private readonly WeatherSystem _weather = default!;

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    public async Task StagesFollowEachOtherWithoutClearSky()
    {
        var map = await CreateScheduledMap(StormSchedule);

        await RunUntilStage(map, WeatherStage.Warning, 10);

        // Небу разрешено быть ясным только в начале первого нарастания и в конце последнего затухания
        await RunSeconds(8);
        for (var second = 8; second < 62; second++)
        {
            await Server.WaitAssertion(() =>
                Assert.That(GetSkyStrength(map), Is.GreaterThan(0.4f), $"The sky cleared at second {second}"));
            await RunSeconds(1);
        }

        await RunUntilStage(map, WeatherStage.Calm, 15);
        await Server.WaitAssertion(() => Assert.That(GetSkyStrength(map), Is.Zero));
        await RunUntilStage(map, WeatherStage.Warning, 25);

        await Server.WaitAssertion(() =>
        {
            var stages = _stages.GetEvents(map).Select(ev => (ev.Stage, ev.Hazardous)).ToArray();
            Assert.That(stages, Is.EqualTo(new[]
            {
                (WeatherStage.Warning, true),
                (WeatherStage.Active, true),
                (WeatherStage.Ending, true),
                (WeatherStage.Calm, false),
                (WeatherStage.Warning, true),
            }));
        });
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    public async Task PausedMapKeepsTheRestOfTheStage()
    {
        var map = await CreateScheduledMap(StormSchedule);

        await RunSeconds(3);
        await Server.WaitPost(() => _map.SetPaused(map, true));
        await RunSeconds(10);
        await Server.WaitPost(() => _map.SetPaused(map, false));

        // Из пяти секунд затишья прошли только три
        await RunSeconds(1);
        Assert.That(await GetStage(map), Is.EqualTo(WeatherStage.Calm));

        await RunSeconds(2);
        Assert.That(await GetStage(map), Is.EqualTo(WeatherStage.Warning));
    }

    [TestCase(10000, 20000, 20, 40, Description = "Before the escalation")]
    [TestCase(-10000, 10000, 30, 30, Description = "Halfway")]
    [TestCase(-20000, -10000, 40, 20, Description = "After the escalation")]
    [PairConfig(nameof(PsDisconnected))]
    public async Task EscalationFollowsRoundTime(int start, int end, int activeSeconds, int calmSeconds)
    {
        var map = await CreateScheduledMap(EscalatingSchedule);

        await Server.WaitAssertion(() =>
        {
            var escalation = SComp<WeatherScheduleComponent>(map).Escalation;
            escalation.Start = _ticker.RoundDuration() + TimeSpan.FromSeconds(start);
            escalation.End = _ticker.RoundDuration() + TimeSpan.FromSeconds(end);
            Assert.That(_schedule.TryStart(map), Is.True);
        });

        await RunUntilStage(map, WeatherStage.Active, 5);
        Assert.That(await RunUntilStage(map, WeatherStage.Calm, 60), Is.EqualTo(activeSeconds).Within(1.5));
        Assert.That(await RunUntilStage(map, WeatherStage.Warning, 60), Is.EqualTo(calmSeconds).Within(1.5));
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    public async Task ForecastSeesTheStormComing()
    {
        var map = await CreateScheduledMap(StormSchedule);

        await Server.WaitAssertion(() =>
        {
            // До бури 5 секунд затишья и 20 секунд предупреждения
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.FromSeconds(20)), Is.False);
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.FromSeconds(30)), Is.True);

            _schedule.SetWarningDuration(map, TimeSpan.FromSeconds(50));
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.FromSeconds(30)), Is.False);

            Assert.That(_schedule.TryStart(map), Is.True);
            Assert.That(_schedule.TryStart(map), Is.False, "The weather was started twice");
        });

        await RunSeconds(45);
        Assert.That(await GetStage(map), Is.EqualTo(WeatherStage.Warning), "The longer warning was ignored");
        await Server.WaitAssertion(() =>
        {
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.FromSeconds(1)), Is.False);
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.FromSeconds(10)), Is.True);
        });

        await RunSeconds(10);
        await Server.WaitAssertion(() => Assert.That(_schedule.IsHazardWithin(map, TimeSpan.Zero), Is.True));
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    public async Task ForecastIgnoresHarmlessWeather()
    {
        var map = await CreateScheduledMap(HarmlessSchedule);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.FromHours(1)), Is.False);

            // Бурю мог включить администратор в обход расписания
            Assert.That(_weather.TryAddWeather(map, Storm, out _), Is.True);
            Assert.That(_schedule.IsHazardWithin(map, TimeSpan.Zero), Is.True);
        });
    }

    [Test]
    public async Task WarningTellsPlayersHowMuchTimeTheyHave()
    {
        var map = await CreateScheduledMap(StormSchedule);
        var controller = _ui.GetUIController<ChatUIController>();
        var oldMessages = controller.History.Count;
        var expected = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var player = SSpawnAtPosition(Human, TestMap!.GridCoords);
            Assert.That(Server.PlayerMan.SetAttachedEntity(ServerSession, player), Is.True);

            expected = Loc.GetString("sunrise-weather-ash-storm-warning", ("seconds", 20));
            Assert.That(_schedule.TryStart(map), Is.True);
        });

        await RunUntilSynced();

        await Client.WaitAssertion(() =>
            Assert.That(
                controller.History.Skip(oldMessages).Select(entry => entry.Msg.Message),
                Does.Contain(expected)));
    }

    private async Task<EntityUid> CreateScheduledMap(EntProtoId schedule)
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(map.MapUid);
            SEntMan.AddComponents(map.MapUid, SProtoMan.Index(schedule), removeExisting: false);
        });

        return map.MapUid;
    }

    private async Task<WeatherStage> GetStage(EntityUid map)
    {
        var stage = WeatherStage.Calm;
        await Server.WaitPost(() => stage = _schedule.GetStage(map));
        return stage;
    }

    /// <summary>
    /// Ждёт начала стадии и возвращает, сколько секунд на это ушло.
    /// </summary>
    private async Task<double> RunUntilStage(EntityUid map, WeatherStage stage, float timeout)
    {
        var start = SGameTiming.CurTime;

        while (await GetStage(map) != stage)
        {
            Assert.That(GetElapsed(), Is.LessThan(timeout), $"{stage} did not start in time");
            await RunSeconds(0.5f);
        }

        return GetElapsed();

        // RunSeconds округляет вверх до целого тика, поэтому сумма шагов разошлась бы с временем игры
        double GetElapsed()
        {
            return (SGameTiming.CurTime - start).TotalSeconds;
        }
    }

    private float GetSkyStrength(EntityUid map)
    {
        return _statusEffects.EnumerateStatusEffects<WeatherStatusEffectComponent>(map)
            .Select(weather => _weather.GetWeatherPercent(weather))
            .DefaultIfEmpty()
            .Max();
    }
}
