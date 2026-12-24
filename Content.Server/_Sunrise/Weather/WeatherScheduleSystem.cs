using System.Linq;
using Content.Server._Sunrise.MapAnnouncements;
using Content.Server.GameTicking;
using Content.Server.Weather;
using Content.Shared.Random.Helpers;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weather;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Weather;

/// <summary>
/// Ведёт карты по расписанию погоды: затишье, предупреждение, сама погода, затухание.
/// </summary>
public sealed partial class WeatherScheduleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MapAnnouncementSystem _announcement = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private WeatherSystem _weather = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WeatherScheduleComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<WeatherScheduleComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextStage = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.FirstDelay.Next(_random));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WeatherScheduleComponent>();
        while (query.MoveNext(out var uid, out var schedule))
        {
            if (_timing.CurTime >= schedule.NextStage)
                StartNextStage((uid, schedule));
        }
    }

    /// <summary>
    /// Текущая стадия погоды. На карте без расписания всегда затишье.
    /// </summary>
    public WeatherStage GetStage(Entity<WeatherScheduleComponent?> map)
    {
        return Resolve(map, ref map.Comp, false) ? map.Comp.Stage : WeatherStage.Calm;
    }

    /// <summary>
    /// Опасна ли погода сейчас или станет опасной раньше, чем через указанное время.
    /// До начала погоды ответ не выдаёт, что выпала безобидная: она считается опасной, если опасная есть в расписании.
    /// </summary>
    public bool IsHazardWithin(Entity<WeatherScheduleComponent?> map, TimeSpan time)
    {
        // Опасную погоду мог включить администратор в обход расписания, поэтому смотрим на неё саму, а не на стадию
        if (_statusEffects.HasEffectComp<WeatherHazardComponent>(map))
            return true;

        if (!Resolve(map, ref map.Comp, false) || map.Comp.Stage is not (WeatherStage.Calm or WeatherStage.Warning))
            return false;

        var remaining = map.Comp.NextStage - _timing.CurTime;
        foreach (var entry in map.Comp.Entries)
        {
            if (!IsHazardous(entry))
                continue;

            var start = remaining;
            if (map.Comp.Stage == WeatherStage.Calm)
                start += GetWarningDuration(map.Comp, entry);

            if (start < time)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Меняет длительность предупреждений о погоде, начиная со следующего.
    /// </summary>
    public void SetWarningDuration(Entity<WeatherScheduleComponent?> map, TimeSpan duration)
    {
        if (Resolve(map, ref map.Comp, false))
            map.Comp.WarningDuration = duration;
    }

    /// <summary>
    /// Прерывает затишье и сразу начинает предупреждение о следующей погоде.
    /// </summary>
    /// <returns>False, если у карты нет расписания или погода уже идёт.</returns>
    public bool TryStart(Entity<WeatherScheduleComponent?> map)
    {
        if (!Resolve(map, ref map.Comp, false) || !CanStart(map.Comp))
            return false;

        StartWarning((map, map.Comp));
        return true;
    }

    private static bool CanStart(WeatherScheduleComponent schedule)
    {
        return schedule.Stage == WeatherStage.Calm && schedule.Entries.Count > 0;
    }

    private void StartNextStage(Entity<WeatherScheduleComponent> map)
    {
        switch (map.Comp.Stage)
        {
            case WeatherStage.Calm when CanStart(map.Comp):
                StartWarning(map);
                break;
            case WeatherStage.Warning when map.Comp.Current is { } entry:
                StartActive(map, entry);
                break;
            case WeatherStage.Active when map.Comp.Current?.Ending is { } ending:
                StartStage(map, WeatherStage.Ending, ending, ending.Duration, overlap: false);
                break;
            default:
                StartCalm(map);
                break;
        }
    }

    private void StartWarning(Entity<WeatherScheduleComponent> map)
    {
        var weights = map.Comp.Entries.ToDictionary(option => option, option => option.Weight);
        var entry = _random.Pick(weights);

        map.Comp.Current = entry;
        StartStage(map, WeatherStage.Warning, entry.Warning, GetWarningDuration(map.Comp, entry), overlap: true);
    }

    private void StartActive(Entity<WeatherScheduleComponent> map, WeatherScheduleEntry entry)
    {
        var escalation = map.Comp.Escalation;
        var seconds = entry.Active.Duration.Next(_random) * Escalate(escalation, escalation.DurationMultiplier);

        StartStage(
            map,
            WeatherStage.Active,
            entry.Active,
            TimeSpan.FromSeconds(seconds),
            overlap: entry.Ending != null);
    }

    private void StartCalm(Entity<WeatherScheduleComponent> map)
    {
        var escalation = map.Comp.Escalation;
        var seconds = map.Comp.Interval.Next(_random) * Escalate(escalation, escalation.IntervalMultiplier);

        map.Comp.Current = null;
        SetStage(map, WeatherStage.Calm, TimeSpan.FromSeconds(seconds));
        RaiseStageChanged(map);
    }

    private void StartStage(
        Entity<WeatherScheduleComponent> map,
        WeatherStage stage,
        WeatherScheduleStage settings,
        TimeSpan duration,
        bool overlap)
    {
        SetStage(map, stage, duration);

        // Эта погода стихает, пока следующая набирает силу. Без нахлёста небо между стадиями прояснялось бы
        var weatherDuration = overlap ? duration + SharedWeatherSystem.ShutdownTime : duration;
        _weather.TryAddWeather(map, settings.Weather, out _, weatherDuration);

        if (settings.Message is { } message)
        {
            var text = Loc.GetString(message, ("seconds", (int) duration.TotalSeconds));
            _announcement.Announce(Transform(map).MapID, text, settings.Sound, map.Comp.MessageColor);
        }

        RaiseStageChanged(map);
    }

    private void SetStage(Entity<WeatherScheduleComponent> map, WeatherStage stage, TimeSpan duration)
    {
        map.Comp.Stage = stage;
        map.Comp.NextStage = _timing.CurTime + duration;
    }

    private void RaiseStageChanged(Entity<WeatherScheduleComponent> map)
    {
        var hazardous = map.Comp.Current is { } entry && IsHazardous(entry);
        var ev = new WeatherStageChangedEvent(map, map.Comp.Stage, hazardous);
        RaiseLocalEvent(map, ref ev, true);
    }

    private bool IsHazardous(WeatherScheduleEntry entry)
    {
        return HasComp<WeatherHazardComponent>(entry.Active.Weather);
    }

    private static TimeSpan GetWarningDuration(WeatherScheduleComponent schedule, WeatherScheduleEntry entry)
    {
        return schedule.WarningDuration ?? entry.Warning.Duration;
    }

    /// <summary>
    /// Значение множителя на текущий момент раунда.
    /// </summary>
    private float Escalate(WeatherEscalation escalation, float multiplier)
    {
        var time = _ticker.RoundDuration();
        if (time >= escalation.End)
            return multiplier;

        if (time <= escalation.Start)
            return 1f;

        var progress = (time - escalation.Start) / (escalation.End - escalation.Start);
        return MathHelper.Lerp(1f, multiplier, (float) progress);
    }
}

/// <summary>
/// Направляется на карту и рассылается всем, когда погода переходит в новую стадию.
/// </summary>
/// <param name="Map">Карта с расписанием погоды.</param>
/// <param name="Stage">Начавшаяся стадия.</param>
/// <param name="Hazardous">Опасна ли погода этого круга. В затишье всегда false.</param>
[ByRefEvent]
public readonly record struct WeatherStageChangedEvent(EntityUid Map, WeatherStage Stage, bool Hazardous);
