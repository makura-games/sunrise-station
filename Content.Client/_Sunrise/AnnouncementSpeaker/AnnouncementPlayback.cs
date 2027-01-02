using Content.Shared._Sunrise.AnnouncementSpeaker;

namespace Content.Client._Sunrise.AnnouncementSpeaker;

internal enum AnnouncementPhase : byte
{
    Signal,
    Pause,
    Speech,
    Finished,
}

/// <summary>
/// Правила последовательности объявления и переходов между позиционными источниками.
/// </summary>
internal static class AnnouncementPlayback
{
    public static readonly TimeSpan SignalPause = StationAnnouncementAudio.SignalPause;

    public static AnnouncementPhase GetPhase(TimeSpan elapsed, TimeSpan signal, TimeSpan speech)
    {
        var leadIn = StationAnnouncementAudio.GetSignalLeadIn(signal);
        if (elapsed < leadIn)
            return AnnouncementPhase.Signal;

        if (speech <= TimeSpan.Zero)
            return AnnouncementPhase.Finished;

        var speechStart = StationAnnouncementAudio.GetSpeechStart(signal);
        if (elapsed < speechStart)
            return AnnouncementPhase.Pause;

        return elapsed < speechStart + speech ? AnnouncementPhase.Speech : AnnouncementPhase.Finished;
    }

    public static bool IsSignalActive(TimeSpan elapsed, TimeSpan signal)
    {
        return signal > TimeSpan.Zero && elapsed < signal;
    }

    public static float GetAttenuation(float audioDistance, float rolloffFactor, float referenceDistance, float maxDistance)
    {
        if (maxDistance <= referenceDistance)
            return audioDistance <= maxDistance ? 1f : 0f;

        var clamped = Math.Clamp(audioDistance, referenceDistance, maxDistance);
        return Math.Clamp(1f - rolloffFactor * (clamped - referenceDistance) / (maxDistance - referenceDistance), 0f, 1f);
    }

    public static float GetAudibility(float distance, float volume, float occlusion)
    {
        return volume / (MathF.Max(1f, distance) * (1f + MathF.Max(0f, occlusion)));
    }

    public static bool ShouldSwitch(float current, float candidate)
    {
        return candidate > current * 1.2f;
    }

    public static float Fade(float weight, bool selected, float frameTime)
    {
        return Math.Clamp(weight + (selected ? 1f : -1f) * frameTime / 0.2f, 0f, 1f);
    }
}
