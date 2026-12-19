using Content.Shared._Sunrise.Audio;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Описание клиентского модификатора слуха (статического или вычисляемого по времени).
/// </summary>
public readonly record struct AudioModifierEntry(
    AudioModifierScope Scope,
    AudioModifierSample StaticSample,
    Func<TimeSpan, AudioModifierSample>? Evaluator,
    TimeSpan? ExpiresAt,
    bool ResetOnLeaveGameplay)
{
    /// <summary>
    /// Возвращает true, если модификатор пересчитывается функцией времени.
    /// </summary>
    public bool IsDynamic => Evaluator != null;

    /// <summary>
    /// Создаёт статический модификатор слуха.
    /// </summary>
    public static AudioModifierEntry Static(
        float gain = 1f,
        float occlusion = 0f,
        AudioModifierScope scope = AudioModifierScope.World,
        TimeSpan? expiresAt = null,
        bool resetOnLeaveGameplay = true)
    {
        return new AudioModifierEntry(
            scope,
            new AudioModifierSample(gain, occlusion).Normalized(),
            null,
            expiresAt,
            resetOnLeaveGameplay);
    }

    /// <summary>
    /// Создаёт динамический модификатор слуха, зависящий от текущего времени игры.
    /// </summary>
    public static AudioModifierEntry Dynamic(
        Func<TimeSpan, AudioModifierSample> evaluator,
        AudioModifierScope scope = AudioModifierScope.World,
        TimeSpan? expiresAt = null,
        bool resetOnLeaveGameplay = true)
    {
        return new AudioModifierEntry(
            scope,
            AudioModifierSample.Identity,
            evaluator,
            expiresAt,
            resetOnLeaveGameplay);
    }

    /// <summary>
    /// Вычисляет нормализованный эффект модификатора на момент времени <paramref name="now"/>.
    /// </summary>
    public AudioModifierSample Evaluate(TimeSpan now)
    {
        if (ExpiresAt != null && now >= ExpiresAt.Value)
            return AudioModifierSample.Identity;

        var sample = Evaluator != null ? Evaluator(now) : StaticSample;
        return sample.Normalized();
    }
}
