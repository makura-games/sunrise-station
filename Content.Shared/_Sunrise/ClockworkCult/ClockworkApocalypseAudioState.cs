using Robust.Shared.Audio.Systems;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Синхронизированная шкала общего затухания, паузы тишины и плавного восстановления звука вокруг финальной волны.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct ClockworkApocalypseAudioState(
    TimeSpan FadeStart,
    TimeSpan FadeEnd,
    TimeSpan SilenceStart,
    TimeSpan RestoreStart,
    TimeSpan End)
{
    public static ClockworkApocalypseAudioState Create(
        TimeSpan startTime,
        float climaxDelay,
        float fadeLeadTime,
        float fadeEndLeadTime,
        float silenceDuration,
        float restoreDelay = 1.0f,
        float restoreDuration = 4.0f,
        float climaxWaveOffset = 0f)
    {
        if (climaxDelay < 5f)
            return new(startTime, startTime, startTime, startTime, startTime);

        var silence = Math.Clamp(silenceDuration, 0f, climaxDelay * 0.25f);
        var fadeLead = Math.Clamp(fadeLeadTime, silence + 0.5f, climaxDelay * 0.5f);
        var fadeEndLead = Math.Clamp(fadeEndLeadTime, silence, Math.Max(silence, fadeLead - 0.1f));
        var restoreStart = startTime + TimeSpan.FromSeconds(climaxDelay + MathF.Max(0f, climaxWaveOffset) + MathF.Max(0f, restoreDelay));
        var end = restoreStart + TimeSpan.FromSeconds(MathF.Max(0f, restoreDuration));

        return new(
            startTime + TimeSpan.FromSeconds(climaxDelay - fadeLead),
            startTime + TimeSpan.FromSeconds(climaxDelay - fadeEndLead),
            startTime + TimeSpan.FromSeconds(climaxDelay - silence),
            restoreStart,
            end);
    }

    public float GetGain(TimeSpan now)
    {
        if (now < FadeStart || now >= End)
            return 1f;

        if (now >= RestoreStart)
        {
            var restoreLength = (End - RestoreStart).TotalSeconds;
            if (restoreLength <= 0.001)
                return 1f;

            var t = (float)Math.Clamp((now - RestoreStart).TotalSeconds / restoreLength, 0.0, 1.0);
            var smooth = t * t * (3f - 2f * t);
            return smooth * smooth;
        }

        if (now >= SilenceStart)
            return 0f;

        var progress = Math.Clamp((now - FadeStart).TotalSeconds / Math.Max(0.1, (FadeEnd - FadeStart).TotalSeconds), 0, 1);
        return SharedAudioSystem.VolumeToGain(-41f * (float)progress);
    }
}
