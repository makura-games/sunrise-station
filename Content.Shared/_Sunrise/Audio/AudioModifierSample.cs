namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Параметры модификации аудиопотока: множитель громкости и дополнительная окклюзия.
/// </summary>
public readonly record struct AudioModifierSample(float Gain = 1f, float Occlusion = 0f)
{
    public static readonly AudioModifierSample Identity = new(1f, 0f);

    /// <summary>
    /// Создаёт нейтральный модификатор слуха (<see cref="Identity"/>).
    /// </summary>
    public AudioModifierSample() : this(1f, 0f)
    {
    }

    /// <summary>
    /// Возвращает true, если модификатор не изменяет звук.
    /// </summary>
    public bool IsIdentity => float.IsFinite(Gain) && Gain >= 1f && Occlusion <= 0f;

    /// <summary>
    /// Приводит значения к безопасным границам (Gain в [0..1], Occlusion >= 0).
    /// </summary>
    public AudioModifierSample Normalized()
    {
        var gain = float.IsFinite(Gain) ? Math.Clamp(Gain, 0f, 1f) : 0f;
        var occlusion = float.IsFinite(Occlusion) ? MathF.Max(0f, Occlusion) : 0f;
        return new AudioModifierSample(gain, occlusion);
    }

    /// <summary>
    /// Комбинирует два модификатора: громкость перемножается, окклюзия складывается.
    /// </summary>
    public AudioModifierSample Combine(AudioModifierSample other)
    {
        var a = Normalized();
        var b = other.Normalized();
        return new AudioModifierSample(a.Gain * b.Gain, a.Occlusion + b.Occlusion);
    }
}
