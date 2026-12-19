using Robust.Shared.Audio;

namespace Content.Shared._Sunrise.AnnouncementSpeaker;

/// <summary>
/// Общие параметры последовательности сигнала и речи.
/// </summary>
public static class StationAnnouncementAudio
{
    public static readonly TimeSpan SignalPause = TimeSpan.FromSeconds(0.15);

    public static TimeSpan GetPlaybackDuration(TimeSpan length, AudioParams parameters)
    {
        return TimeSpan.FromSeconds(Math.Max(0, length.TotalSeconds - parameters.PlayOffsetSeconds) / Math.Max(0.01f, parameters.Pitch));
    }

    /// <summary>
    /// Возвращает полную длительность сигнала, который должен завершиться до начала речи.
    /// </summary>
    public static TimeSpan GetSignalLeadIn(TimeSpan signalDuration)
    {
        return signalDuration > TimeSpan.Zero ? signalDuration : TimeSpan.Zero;
    }

    /// <summary>
    /// Возвращает смещение старта речи относительно начала объявления.
    /// </summary>
    public static TimeSpan GetSpeechStart(TimeSpan signalDuration)
    {
        return signalDuration <= TimeSpan.Zero ? TimeSpan.Zero : GetSignalLeadIn(signalDuration) + SignalPause;
    }

    /// <summary>
    /// Возвращает время, в течение которого объявление удерживает очередь станции.
    /// </summary>
    public static TimeSpan GetQueueDuration(TimeSpan signalDuration, TimeSpan speechDuration)
    {
        if (signalDuration <= TimeSpan.Zero && speechDuration <= TimeSpan.Zero)
            return TimeSpan.Zero;

        if (speechDuration <= TimeSpan.Zero)
            return GetSignalLeadIn(signalDuration);

        return GetSpeechStart(signalDuration) + speechDuration;
    }
}
