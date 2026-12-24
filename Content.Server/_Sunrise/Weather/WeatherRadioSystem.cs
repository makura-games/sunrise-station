using Content.Shared._Sunrise.Weather;
using Content.Shared.Examine;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Weather;

/// <summary>
/// Обновляет экраны погодных приёмников и подаёт сигнал, когда прогноз становится хуже.
/// </summary>
public sealed partial class WeatherRadioSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WeatherScheduleSystem _schedule = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WeatherRadioComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<WeatherRadioComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Forecast switch
        {
            WeatherForecast.Calm => "sunrise-weather-radio-calm",
            WeatherForecast.Warning => "sunrise-weather-radio-warning",
            WeatherForecast.Storm => "sunrise-weather-radio-storm",
            _ => "sunrise-weather-radio-silent",
        }));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateInterval;

        var query = EntityQueryEnumerator<WeatherRadioComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var radio, out var xform))
        {
            var forecast = xform.MapUid is { } map ? GetForecast(map, radio.WarningTime) : WeatherForecast.Silent;
            if (forecast == radio.Forecast)
                continue;

            if (forecast > radio.Forecast && forecast >= WeatherForecast.Warning)
                _audio.PlayPvs(radio.Sound, uid);

            radio.Forecast = forecast;
            _appearance.SetData(uid, WeatherRadioVisuals.Forecast, forecast);
        }
    }

    private WeatherForecast GetForecast(EntityUid map, TimeSpan warningTime)
    {
        if (_schedule.IsHazardWithin(map, TimeSpan.Zero))
            return WeatherForecast.Storm;

        if (_schedule.IsHazardWithin(map, warningTime))
            return WeatherForecast.Warning;

        return HasComp<WeatherScheduleComponent>(map) ? WeatherForecast.Calm : WeatherForecast.Silent;
    }
}
