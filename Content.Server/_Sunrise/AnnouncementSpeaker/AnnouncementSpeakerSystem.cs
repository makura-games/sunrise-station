using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading.Tasks;
using Content.Server._Sunrise.TTS;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.AnnouncementSpeaker;

/// <summary>
/// Управляет станционными громкоговорителями объявлений, заменяя глобальные объявления пространственным звуком через сеть динамиков.
/// </summary>
public sealed partial class AnnouncementSpeakerSystem : EntitySystem
{
    /// <summary>
    /// Объявление, ожидающее воспроизведения в очереди.
    /// </summary>
    private sealed record QueuedAnnouncement(EntityUid Station, string Message, ResolvedSoundSpecifier? AnnouncementSound,
        AudioParams? AnnouncementSoundParams, string? AnnounceVoice, byte[]? TtsData)
    {
        public TimeSpan QueuedAt { get; init; }
    }

    [Dependency] private SharedAudioSystem _audioSystem = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TTSSystem _ttsSystem = default!;

    private static readonly ProtoId<TTSVoicePrototype> FallbackVoice = "FatherGrigori";

    private bool _isEnabled;
    private string _defaultAnnounceVoice = "Hanson";
    private string _announceEffect = string.Empty;

    // Очередь для предотвращения наложения объявлений друг на друга.
    private readonly Queue<QueuedAnnouncement> _announcementQueue = new();
    private bool _isPlayingAnnouncement = false;
    private TimeSpan _currentAnnouncementEndTime;
    private const float AnnouncementDurationEstimate = 5.0f; // Оценочная длительность объявления без TTS (5 секунд).

    public override void Initialize()
    {
        base.Initialize();
        _cfg.OnValueChanged(SunriseCCVars.TTSEnabled, v => _isEnabled = v, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSAnnounceEffect, OnAnnounceEffectChanged, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        ProcessAnnouncementQueue();
    }

    private void OnAnnounceEffectChanged(string value)
    {
        _announceEffect = value;
    }

    /// <summary>
    /// Обрабатывает очередь объявлений и запускает следующее, когда текущее завершилось.
    /// </summary>
    private void ProcessAnnouncementQueue()
    {
        if (_isPlayingAnnouncement && _timing.CurTime >= _currentAnnouncementEndTime)
        {
            _isPlayingAnnouncement = false;
        }

        if (!_isPlayingAnnouncement && _announcementQueue.Count > 0)
        {
            var announcement = _announcementQueue.Dequeue();
            PlayAnnouncementNow(announcement);
        }
    }

    /// <summary>
    /// Немедленно воспроизводит объявление без постановки в очередь.
    /// </summary>
    private void PlayAnnouncementNow(QueuedAnnouncement announcement)
    {
        var duration = TimeSpan.FromSeconds(AnnouncementDurationEstimate);
        if (announcement.TtsData != null)
            duration = GetAudioDurationFromBytes(announcement.TtsData);
        _isPlayingAnnouncement = true;
        _currentAnnouncementEndTime = _timing.CurTime + duration;

        var ev = new AnnouncementSpeakerEvent(
            announcement.Station,
            announcement.Message,
            announcement.AnnouncementSound,
            announcement.AnnouncementSoundParams,
            announcement.AnnounceVoice,
            announcement.TtsData
        );

        RaiseLocalEvent(ref ev);
    }

    /// <summary>
    /// Возвращает все громкоговорители объявлений на указанной станции.
    /// </summary>
    public List<EntityUid> GetStationSpeakers(EntityUid station)
    {
        var speakers = new List<EntityUid>();

        if (!TryComp<StationDataComponent>(station, out var stationData))
            return speakers;

        foreach (var grid in stationData.Grids)
        {
            var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var speakerComp, out var xform))
            {
                if (xform.GridUid == grid)
                {
                    speakers.Add(uid);
                }
            }
        }

        return speakers;
    }

    /// <summary>
    /// Отправляет объявление на все громкоговорители указанной станции с использованием очереди.
    /// </summary>
    public async void DispatchAnnouncementToSpeakers(EntityUid station, string message, SoundSpecifier? announcementSound = null, string? announceVoice = null)
    {
        var resolvedSound = announcementSound != null ? _audioSystem.ResolveSound(announcementSound) : null;
        var soundParams = announcementSound?.Params;
        if (!_isEnabled)
            return;
        if (!GetVoicePrototype(announceVoice ?? _defaultAnnounceVoice, out var protoVoice))
            return;
        var generatedTts = await GenerateTtsForAnnouncement(message, protoVoice);

        var queuedAnnouncement = new QueuedAnnouncement(station, message, resolvedSound, soundParams, announceVoice, generatedTts)
        {
            QueuedAt = _timing.CurTime
        };

        if (!_isPlayingAnnouncement)
        {
            PlayAnnouncementNow(queuedAnnouncement);
        }
        else
        {
            _announcementQueue.Enqueue(queuedAnnouncement);
        }
    }

    /// <summary>
    /// Отправляет объявление на громкоговорители всех станций с использованием очереди.
    /// </summary>
    public async void DispatchAnnouncementToAllStations(string message, SoundSpecifier? announcementSound = null, string? announceVoice = null)
    {
        var resolvedSound = announcementSound != null ? _audioSystem.ResolveSound(announcementSound) : null;
        var soundParams = announcementSound?.Params;
        if (!_isEnabled)
            return;
        if (!GetVoicePrototype(announceVoice ?? _defaultAnnounceVoice, out var protoVoice))
            return;
        var generatedTts = await GenerateTtsForAnnouncement(message, protoVoice);

        var stationQuery = EntityQueryEnumerator<StationDataComponent>();
        while (stationQuery.MoveNext(out var stationUid, out var stationData))
        {
            if (!HasStationSpeakers(stationData))
                continue;

            var queuedAnnouncement = new QueuedAnnouncement(stationUid, message, resolvedSound, soundParams, announceVoice, generatedTts)
            {
                QueuedAt = _timing.CurTime
            };

            if (!_isPlayingAnnouncement)
            {
                PlayAnnouncementNow(queuedAnnouncement);
            }
            else
            {
                _announcementQueue.Enqueue(queuedAnnouncement);
            }
        }
    }

    private bool HasStationSpeakers(StationDataComponent stationData)
    {
        foreach (var grid in stationData.Grids)
        {
            var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Возвращает прототип голоса по идентификатору или голос по умолчанию.
    /// </summary>
    private bool GetVoicePrototype(ProtoId<TTSVoicePrototype> voiceId, [NotNullWhen(true)] out TTSVoicePrototype? voicePrototype)
    {
        if (!ProtoMan.TryIndex(voiceId, out voicePrototype))
        {
            return ProtoMan.TryIndex(FallbackVoice, out voicePrototype);
        }
        return true;
    }

    /// <summary>
    /// Генерирует TTS-аудио для объявления с эффектом мегафона.
    /// </summary>
    private async Task<byte[]?> GenerateTtsForAnnouncement(string text, TTSVoicePrototype voicePrototype)
    {
        try
        {
            return await _ttsSystem.GenerateTTS(text, voicePrototype, _announceEffect);
        }
        catch (Exception e)
        {
            Logger.Error($"TTS System error in announcement generation: {e.Message}");
        }
        return null;
    }

    /// <summary>
    /// Проверяет, есть ли рядом с игроком работающие громкоговорители объявлений.
    /// </summary>
    public bool HasWorkingSpeakersNearby(EntityUid playerEntity)
    {
        if (!TryComp(playerEntity, out TransformComponent? playerTransform))
            return false;

        var playerPos = playerTransform.Coordinates;

        var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
        while (query.MoveNext(out var speakerUid, out var speakerComp, out var speakerTransform))
        {
            if (!speakerComp.Enabled)
                continue;

            if (speakerComp.RequiresPower)
            {
                if (!TryComp<ApcPowerReceiverComponent>(speakerUid, out var powerReceiver) || !powerReceiver.Powered)
                    continue;
            }

            if (playerPos.TryDistance(EntityManager, speakerTransform.Coordinates, out var distance) &&
                distance <= speakerComp.Range)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Проверяет наличие хотя бы одного работающего громкоговорителя на всех станциях.
    /// </summary>
    public bool HasAnyWorkingSpeakers()
    {
        var query = EntityQueryEnumerator<AnnouncementSpeakerComponent>();
        while (query.MoveNext(out var speakerUid, out var speakerComp))
        {
            if (!speakerComp.Enabled)
                continue;

            if (speakerComp.RequiresPower)
            {
                if (!TryComp<ApcPowerReceiverComponent>(speakerUid, out var powerReceiver) || !powerReceiver.Powered)
                    continue;
            }

            return true;
        }

        return false;
    }

    private static TimeSpan GetWavDurationFromBytes(byte[] wavData)
    {
        // Заголовок PCM WAV занимает 44 байта.
        if (wavData.Length < 44)
            return TimeSpan.Zero;
        int sampleRate = BitConverter.ToInt32(wavData, 24);
        short channels = BitConverter.ToInt16(wavData, 22);
        short bitsPerSample = BitConverter.ToInt16(wavData, 34);
        int dataSize = BitConverter.ToInt32(wavData, 40);
        int bytesPerSample = bitsPerSample / 8;
        int totalSamples = dataSize / (bytesPerSample * channels);
        if (sampleRate <= 0 || channels <= 0 || bitsPerSample <= 0)
            return TimeSpan.Zero;
        double durationSeconds = (double)totalSamples / sampleRate;
        return TimeSpan.FromSeconds(durationSeconds);
    }

    private static TimeSpan GetAudioDurationFromBytes(byte[] audioData, string? fileType = null)
    {
        if (fileType == "wav" || (audioData.Length > 12 && audioData[0] == 'R' && audioData[1] == 'I' && audioData[2] == 'F' && audioData[8] == 'W' && audioData[9] == 'A' && audioData[10] == 'V'))
        {
            return GetWavDurationFromBytes(audioData);
        }
        if (fileType == "ogg" || (audioData.Length > 4 && audioData[0] == 'O' && audioData[1] == 'g' && audioData[2] == 'g' && audioData[3] == 'S'))
        {
            try
            {
                var nvorbisType = Type.GetType("NVorbis.VorbisReader, NVorbis");
                if (nvorbisType != null)
                {
                    using var stream = new MemoryStream(audioData);
                    using var reader = (IDisposable)Activator.CreateInstance(nvorbisType, stream, false)!;
                    var totalTimeProp = nvorbisType.GetProperty("TotalTime");
                    if (totalTimeProp != null)
                    {
                        var totalTime = totalTimeProp.GetValue(reader);
                        if (totalTime is TimeSpan ts)
                            return ts;
                    }
                }
            }
            catch
            {
                // NVorbis не доступен или ошибка — fallback
            }
            double fallbackBitrate = 128000.0; // 128 кбит/с
            double duration = audioData.Length * 8.0 / fallbackBitrate;
            return TimeSpan.FromSeconds(duration);
        }
        return TimeSpan.Zero;
    }
}
