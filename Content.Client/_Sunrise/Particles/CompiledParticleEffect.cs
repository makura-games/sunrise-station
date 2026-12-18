using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Таблицы, один раз рассчитанные из кривых прототипа, чтобы не интерполировать ключи для каждой частицы.
/// </summary>
public sealed class CompiledParticleEffect
{
    private const int SampleCount = 64;

    public readonly float[]? AlphaOverLifetime;
    public readonly Color[]? ColorOverLifetime;
    public readonly float[]? EmissionOverTime;
    public readonly Vector2[]? ForceOverLifetime;
    public readonly float[]? SizeOverLifetime;
    public readonly float[]? SpeedOverLifetime;
    public readonly Vector2[]? VelocityOverLifetime;

    /// <summary>Время срабатывания всплесков в секундах.</summary>
    public readonly float[] BurstTimes;

    public CompiledParticleEffect(ParticleEffectPrototype prototype)
    {
        AlphaOverLifetime = Compile(prototype.AlphaOverLifetime, MathHelper.Lerp);
        ColorOverLifetime = Compile(prototype.ColorOverLifetime, Color.InterpolateBetween);
        EmissionOverTime = Compile(prototype.EmissionOverTime, MathHelper.Lerp);
        ForceOverLifetime = Compile(prototype.ForceOverLifetime, Vector2.Lerp);
        SizeOverLifetime = Compile(prototype.SizeOverLifetime, MathHelper.Lerp);
        SpeedOverLifetime = Compile(prototype.SpeedOverLifetime, MathHelper.Lerp);
        VelocityOverLifetime = Compile(prototype.VelocityOverLifetime, Vector2.Lerp);

        BurstTimes = new float[prototype.Bursts.Count];
        for (var index = 0; index < BurstTimes.Length; index++)
            BurstTimes[index] = (float)prototype.Bursts[index].Time.TotalSeconds;
    }

    /// <summary>Интерполирует скалярную кривую по нормализованному времени.</summary>
    public static float Sample(float[] samples, float time)
    {
        var (lower, upper, fraction) = GetSampleRange(samples.Length, time);
        return samples[lower] + (samples[upper] - samples[lower]) * fraction;
    }

    /// <summary>Интерполирует векторную кривую по нормализованному времени.</summary>
    public static Vector2 Sample(Vector2[] samples, float time)
    {
        var (lower, upper, fraction) = GetSampleRange(samples.Length, time);
        return Vector2.Lerp(samples[lower], samples[upper], fraction);
    }

    /// <summary>Интерполирует цветовую кривую по нормализованному времени.</summary>
    public static Color Sample(Color[] samples, float time)
    {
        var (lower, upper, fraction) = GetSampleRange(samples.Length, time);
        return Color.InterpolateBetween(samples[lower], samples[upper], fraction);
    }

    private static (int Lower, int Upper, float Fraction) GetSampleRange(int length, float time)
    {
        var scaled = Math.Clamp(time, 0f, 1f) * (length - 1);
        var lower = (int)scaled;
        return (lower, Math.Min(lower + 1, length - 1), scaled - lower);
    }

    private static TValue[]? Compile<TValue>(
        IReadOnlyList<IParticleCurveKey<TValue>> curve,
        Func<TValue, TValue, float, TValue> lerp)
    {
        if (curve.Count == 0)
            return null;

        var samples = new TValue[SampleCount];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = SampleCurve(curve, index / (float)(samples.Length - 1), lerp);
        return samples;
    }

    // Ключи кривой должны идти по возрастанию времени.
    private static TValue SampleCurve<TValue>(
        IReadOnlyList<IParticleCurveKey<TValue>> curve,
        float time,
        Func<TValue, TValue, float, TValue> lerp)
    {
        IParticleCurveKey<TValue>? previous = null;
        IParticleCurveKey<TValue>? next = null;
        foreach (var key in curve)
        {
            if (key.Time > time)
            {
                next = key;
                break;
            }

            previous = key;
        }

        if (previous == null)
            return curve[0].Value;

        if (next == null)
            return previous.Value;

        var span = next.Time - previous.Time;
        return span <= 0f
            ? previous.Value
            : lerp(previous.Value, next.Value, (time - previous.Time) / span);
    }
}
