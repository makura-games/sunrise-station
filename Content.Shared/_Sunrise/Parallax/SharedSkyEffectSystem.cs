using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Parallax;

/// <summary>
/// Общая логика эффектов неба: запуск и остановка записей на карте, а также расчёт
/// их текущего веса с учётом плавного появления, угасания и пульсации.
/// Изменяет состояние только сервер, клиент использует расчёт веса для отрисовки.
/// </summary>
public abstract partial class SharedSkyEffectSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    /// <summary>
    /// Запускает эффект неба на карте.
    /// </summary>
    /// <param name="map">Сущность карты.</param>
    /// <param name="effect">Прототип эффекта.</param>
    /// <param name="duration">
    /// При <see langword="null"/> или нуле используется <see cref="SkyEffectPrototype.FallbackDuration"/>.
    /// Если в прототипе её нет, эффект действует до явной остановки.
    /// </param>
    /// <returns>Идентификатор записи для последующей остановки.</returns>
    public int StartEffect(EntityUid map, ProtoId<SkyEffectPrototype> effect, TimeSpan? duration = null)
    {
        var skyEffects = EnsureComp<SkyEffectsComponent>(map);
        var now = _timing.CurTime;

        var prototype = _prototype.Index(effect);
        if (duration == null || duration == TimeSpan.Zero)
            duration = prototype.FallbackDuration;

        if (prototype.FallbackDuration != null)
        {
            // Шейдер пролёта рисует одну траекторию. Старая запись не должна вытеснять новую при равном весе.
            skyEffects.Effects.RemoveAll(entry => entry.Effect == effect);
        }

        TimeSpan? end = null;
        if (duration is { } length)
            end = now + Max(length, prototype.MinDuration);

        var id = skyEffects.NextId++;
        skyEffects.Effects.Add(new SkyEffectEntry(id, effect, now, end));
        UpdateSun((map, skyEffects));
        Dirty(map, skyEffects);
        return id;
    }

    /// <summary>
    /// Обновляет сведения о солнце на карте. Источник угла есть только у сервера.
    /// </summary>
    protected virtual void UpdateSun(Entity<SkyEffectsComponent> map)
    {
    }

    /// <summary>
    /// Текущее направление на солнце для карты с учётом его движения с момента синхронизации.
    /// </summary>
    public Angle GetSunAngle(SkyEffectsComponent skyEffects)
    {
        var elapsed = (_timing.CurTime - skyEffects.SunAngleTime).TotalSeconds;
        return new Angle(skyEffects.SunAngle.Theta + skyEffects.SunAngularVelocity * elapsed).Reduced();
    }

    /// <summary>
    /// Переводит эффект в фазу угасания. Минимальная длительность прототипа при этом соблюдается.
    /// </summary>
    /// <returns><see langword="true"/>, если запись найдена и её время завершения изменилось.</returns>
    public bool StopEffect(Entity<SkyEffectsComponent?> map, int id)
    {
        if (!Resolve(map, ref map.Comp, false))
            return false;

        var effects = map.Comp.Effects;
        for (var i = 0; i < effects.Count; i++)
        {
            var entry = effects[i];
            if (entry.Id != id)
                continue;

            if (!TryGetStopTime(entry, out var end))
                return false;

            effects[i] = entry with { End = end };
            Dirty(map, map.Comp);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Переводит все эффекты карты в фазу угасания.
    /// </summary>
    public void StopAllEffects(Entity<SkyEffectsComponent?> map)
    {
        if (!Resolve(map, ref map.Comp, false))
            return;

        var changed = false;
        var effects = map.Comp.Effects;
        for (var i = 0; i < effects.Count; i++)
        {
            if (!TryGetStopTime(effects[i], out var end))
                continue;

            effects[i] = effects[i] with { End = end };
            changed = true;
        }

        if (changed)
            Dirty(map, map.Comp);
    }

    /// <summary>
    /// Удаляет записи, угасание которых завершилось, а также записи с удалёнными прототипами.
    /// </summary>
    protected void RemoveExpiredEffects(Entity<SkyEffectsComponent> map, TimeSpan now)
    {
        var effects = map.Comp.Effects;
        var changed = false;
        for (var i = effects.Count - 1; i >= 0; i--)
        {
            var entry = effects[i];
            if (_prototype.TryIndex(entry.Effect, out var effect) && !IsExpired(entry, effect, now))
                continue;

            effects.RemoveAt(i);
            changed = true;
        }

        if (changed)
            Dirty(map);
    }

    /// <summary>
    /// Возвращает вес эффекта от 0 до 1 в указанный момент времени.
    /// </summary>
    public static float GetWeight(in SkyEffectEntry entry, SkyEffectPrototype effect, TimeSpan now)
    {
        var fadeIn = GetFadeProgress(now - entry.Start, effect.FadeIn);
        var fadeOut = 1f;
        if (entry.End is { } end && now > end)
            fadeOut = 1f - GetFadeProgress(now - end, effect.FadeOut);

        var weight = SmoothStep(fadeIn) * SmoothStep(fadeOut);
        if (weight <= 0f || effect.PulsePeriod <= TimeSpan.Zero || effect.PulseAmount <= 0f)
            return weight;

        // Пульсация начинается с полной силы, чтобы появление эффекта не выглядело провалом.
        var phase = (now - entry.Start).TotalSeconds / effect.PulsePeriod.TotalSeconds;
        var pulse = 0.5f - 0.5f * MathF.Cos((float) (phase * Math.Tau));
        return weight * (1f - Math.Clamp(effect.PulseAmount, 0f, 1f) * pulse);
    }

    /// <summary>
    /// Проверяет, закончилось ли угасание эффекта и можно ли удалить запись.
    /// </summary>
    public static bool IsExpired(in SkyEffectEntry entry, SkyEffectPrototype effect, TimeSpan now)
    {
        return entry.End is { } end && now >= end + effect.FadeOut;
    }

    private bool TryGetStopTime(in SkyEffectEntry entry, out TimeSpan end)
    {
        var now = _timing.CurTime;
        end = Max(now, entry.Start + GetMinDuration(entry.Effect));

        // Уже завершающийся эффект не продлеваем.
        if (entry.End is { } currentEnd && currentEnd <= end)
            return false;

        return true;
    }

    private TimeSpan GetMinDuration(ProtoId<SkyEffectPrototype> effect)
    {
        return _prototype.TryIndex(effect, out var prototype) ? prototype.MinDuration : TimeSpan.Zero;
    }

    private static float GetFadeProgress(TimeSpan elapsed, TimeSpan fade)
    {
        if (fade <= TimeSpan.Zero)
            return elapsed >= TimeSpan.Zero ? 1f : 0f;

        return Math.Clamp((float) (elapsed.TotalSeconds / fade.TotalSeconds), 0f, 1f);
    }

    private static float SmoothStep(float value)
    {
        return value * value * (3f - 2f * value);
    }

    private static TimeSpan Max(TimeSpan first, TimeSpan second)
    {
        return first > second ? first : second;
    }
}
