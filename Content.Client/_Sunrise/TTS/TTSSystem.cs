using System.IO;
using Content.Client._Sunrise.Schizophrenia;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Ghost.Components;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Client._Sunrise.TTS;

/// <summary>
/// Plays TTS audio in world
/// </summary>
// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IAudioManager _audioManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private SharedTransformSystem _xformSystem = default!;
    [Dependency] private ClientSchizophreniaSystem _schizophrenia = default!;

    private const int WavSignatureStart = 8;
    private const int MaxSignatureLength = 12;

    private ISawmill _sawmill = default!;

    private float _volume;
    private float _radioVolume;
    private int _fileIdx;
    private bool _isQueueEnabled;
    private bool _ghostRadioEnabled;
    private bool _ttsClientEnable;
    private readonly Queue<QueuedTts> _ttsQueue = new();
    private readonly record struct QueuedTts(byte[] Data, TtsType TtsType, EntityUid? Source = null);

    private (EntityUid Entity, AudioComponent Component)? _currentPlaying;
    private readonly Dictionary<TTSPlaybackGroup, (EntityUid Entity, AudioComponent Component)> _groupedPlaying = new();
    private readonly List<(AudioStream Stream, List<EntityUid> Entities)> _activeStreams = new();

    public enum TtsType
    {
        Voice,
        Radio
    }

    public override void Initialize()
    {
        _sawmill = Logger.GetSawmill("tts");
        _cfg.OnValueChanged(SunriseCCVars.TTSVolume, OnTtsVolumeChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSRadioVolume, OnTtsRadioVolumeChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSClientEnabled, OnTtsClientEnabledChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSClientQueueEnabled, OnTTSQueueOptionChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSRadioGhostEnabled, OnTtsRadioGhostChanged, true);
        SubscribeNetworkEvent<PlayTTSEvent>(OnPlayTTS);
        SubscribeNetworkEvent<StopTTSEvent>(OnStopTTS);
        SubscribeNetworkEvent<PlayMultiSpeakerTTSEvent>(OnPlayMultiSpeakerTTS);
        _netManager.Connected += OnConnected;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(SunriseCCVars.TTSVolume, OnTtsVolumeChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSRadioVolume, OnTtsRadioVolumeChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSClientEnabled, OnTtsClientEnabledChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSClientQueueEnabled, OnTTSQueueOptionChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSRadioGhostEnabled, OnTtsRadioGhostChanged);

        DisposeAllStreams();
        _currentPlaying = null;
        _groupedPlaying.Clear();
        _ttsQueue.Clear();
        _netManager.Connected -= OnConnected;

    }

    public void RequestPreviewTts(string voiceId)
    {
        RaiseNetworkEvent(new RequestPreviewTTSEvent(voiceId));
    }

    private void OnTtsVolumeChanged(float volume)
    {
        _volume = volume;
    }

    private void OnTtsRadioVolumeChanged(float volume)
    {
        _radioVolume = volume;
    }

    private void OnTTSQueueOptionChanged(bool option)
    {
        _isQueueEnabled = option;
    }

    private void OnTtsClientEnabledChanged(bool option)
    {
        _ttsClientEnable = option;
        if (_netManager.IsConnected)
            RaiseNetworkEvent(new ClientOptionTTSEvent(_ttsClientEnable));
    }

    private void OnTtsRadioGhostChanged(bool option)
    {
        _ghostRadioEnabled = option;
    }

    private void OnConnected(object? sender, NetChannelArgs args)
    {
        RaiseNetworkEvent(new ClientOptionTTSEvent(_ttsClientEnable));
    }

    private void PlayNextInQueue()
    {
        while (_ttsQueue.Count > 0)
        {
            var entry = _ttsQueue.Dequeue();

            if (_schizophrenia.ShouldSuppressTts(entry.Source, entry.TtsType == TtsType.Radio))
                continue;

            var volume = 0f;
            switch (entry.TtsType)
            {
                case TtsType.Radio:
                    volume = _radioVolume;
                    break;
                case TtsType.Voice:
                    volume = _volume;
                    break;
            }

            var finalParams = AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(volume));

            _currentPlaying = PlayTTSBytes(entry.Data, null, finalParams, true);
            return;
        }
    }

    private void OnPlayTTS(PlayTTSEvent ev)
    {
        var volume = ev.IsRadio ? _radioVolume : _volume;

        if (ev.PlaybackGroup != TTSPlaybackGroup.None)
            StopTtsPlaybackGroup(ev.PlaybackGroup);

        if (volume == 0)
            return;

        var entity = GetEntity(ev.SourceUid);
        if (_schizophrenia.ShouldSuppressTts(entity, ev.IsRadio))
            return;

        if (ev.IsRadio)
        {
            var localEntity = _playerManager.LocalEntity;
            if (!_ghostRadioEnabled && localEntity.HasValue && HasComp<GhostComponent>(localEntity.Value))
                return;

            if (_isQueueEnabled && ev.PlaybackGroup == TTSPlaybackGroup.None)
            {
                var entry = new QueuedTts(ev.Data, TtsType.Radio, entity);

                _ttsQueue.Enqueue(entry);
                return;
            }
        }

        volume = SharedAudioSystem.GainToVolume(volume * ev.VolumeModifier);

        var audioParams = AudioParams.Default.WithVolume(volume);

        var playing = PlayTTSBytes(ev.Data, entity, audioParams);
        TrackTtsPlaybackGroup(ev.PlaybackGroup, playing);
    }

    private void OnStopTTS(StopTTSEvent ev)
    {
        StopTtsPlaybackGroup(ev.PlaybackGroup);
    }

    private void TrackTtsPlaybackGroup(
        TTSPlaybackGroup playbackGroup,
        (EntityUid Entity, AudioComponent Component)? playing)
    {
        if (playbackGroup == TTSPlaybackGroup.None || playing == null)
            return;

        _groupedPlaying[playbackGroup] = playing.Value;
    }

    private void StopTtsPlaybackGroup(TTSPlaybackGroup playbackGroup)
    {
        if (playbackGroup == TTSPlaybackGroup.None)
            return;

        if (!_groupedPlaying.Remove(playbackGroup, out var playing))
            return;

        _audio.Stop(playing.Entity, playing.Component);
    }

    private static bool HasOggSignature(byte[] data)
    {
        return data[0] == (byte) 'O' &&
               data[1] == (byte) 'g' &&
               data[2] == (byte) 'g' &&
               data[3] == (byte) 'S';
    }

    private static bool HasWavSignature(byte[] data)
    {
        return data[0] == (byte) 'R' &&
               data[1] == (byte) 'I' &&
               data[2] == (byte) 'F' &&
               data[3] == (byte) 'F' &&
               data[WavSignatureStart] == (byte) 'W' &&
               data[WavSignatureStart + 1] == (byte) 'A' &&
               data[WavSignatureStart + 2] == (byte) 'V' &&
               data[WavSignatureStart + 3] == (byte) 'E';
    }

    private AudioStream? LoadTtsAudioStream(byte[] data)
    {
        if (data.Length < MaxSignatureLength)
            return null;

        var name = $"/TTS/{_fileIdx++}.ogg";
        try
        {
            using var stream = new MemoryStream(data, writable: false);

            if (HasOggSignature(data))
                return _audioManager.LoadAudioOggVorbis(stream, name);

            if (HasWavSignature(data))
                return _audioManager.LoadAudioWav(stream, name);

            _sawmill.Error("Unsupported TTS audio format: expected Ogg Vorbis or WAV");
            return null;
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Failed to decode TTS audio: {ex.Message}");
            return null;
        }
    }

    private (EntityUid Entity, AudioComponent Component)? PlayTTSStream(
        AudioStream stream,
        EntityUid? sourceUid = null,
        AudioParams? audioParams = null,
        bool globally = false)
    {
        var finalParams = audioParams ?? AudioParams.Default;
        (EntityUid Entity, AudioComponent Component)? playing;
        if (globally)
        {
            playing = _audio.PlayGlobal(stream, null, finalParams);
        }
        else if (sourceUid != null)
        {
            playing = _audio.PlayEntity(stream, sourceUid.Value, null, finalParams);
        }
        else
        {
            playing = _audio.PlayGlobal(stream, null, finalParams);
        }

        if (playing is { } started)
            _activeStreams.Add((stream, new List<EntityUid>(1) { started.Entity }));
        else
            stream.Dispose();

        return playing;
    }

    private (EntityUid Entity, AudioComponent Component)? PlayTTSStreamAtCoordinates(
        AudioStream stream,
        EntityCoordinates coordinates,
        AudioParams? audioParams = null)
    {
        return _audio.PlayStatic(stream, coordinates, null, audioParams);
    }

    private void CleanupFinishedStreams()
    {
        for (var i = _activeStreams.Count - 1; i >= 0; i--)
        {
            var (stream, entities) = _activeStreams[i];
            var anyAlive = false;
            for (var j = 0; j < entities.Count; j++)
            {
                if (!Deleted(entities[j]))
                {
                    anyAlive = true;
                    break;
                }
            }

            if (anyAlive)
                continue;

            stream.Dispose();
            _activeStreams.RemoveAt(i);
        }
    }

    private void DisposeAllStreams()
    {
        foreach (var (stream, _) in _activeStreams)
        {
            stream.Dispose();
        }

        _activeStreams.Clear();
    }

    private void OnPlayMultiSpeakerTTS(PlayMultiSpeakerTTSEvent ev)
    {
        if (_volume == 0)
            return;

        var stream = LoadTtsAudioStream(ev.SoundData);

        if (stream == null)
            return;

        var startedEntities = new List<EntityUid>(ev.Speakers.Count);

        foreach (var speaker in ev.Speakers)
        {
            var volumeModifier = speaker.VolumeModifier;

            if (ev.VolumeModifier != null)
                volumeModifier *= ev.VolumeModifier.Value;

            if (volumeModifier <= 0f)
                continue;

            var coordinates = _xformSystem.ToCoordinates(speaker.Coordinates);

            if (!coordinates.IsValid(EntityManager))
                continue;

            var audioParams = AudioParams.Default
                .WithVolume(SharedAudioSystem.GainToVolume(_volume * volumeModifier))
                .WithMaxDistance(ev.MaxDistance ?? speaker.MaxDistance);

            var playing = PlayTTSStreamAtCoordinates(stream, coordinates, audioParams);
            if (playing is { } started)
                startedEntities.Add(started.Entity);
        }

        if (startedEntities.Count > 0)
            _activeStreams.Add((stream, startedEntities));
        else
            stream.Dispose();
    }

    private (EntityUid Entity, AudioComponent Component)? PlayTTSBytes(byte[] data, EntityUid? sourceUid = null, AudioParams? audioParams = null, bool globally = false)
    {
        if (data.Length == 0)
            return null;

        // если sourceUid.Value.Id == 0 то значит эта сущность не прогружена на стороне клиента
        if (sourceUid is { Id: 0 } && !globally)
            return null;

        _sawmill.Debug($"Play TTS audio {data.Length} bytes from {sourceUid} entity");

        var stream = LoadTtsAudioStream(data);
        if (stream == null)
            return null;

        return PlayTTSStream(stream, sourceUid, audioParams, globally);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        CleanupFinishedStreams();

        if (_currentPlaying.HasValue)
        {
            var (entity, component) = _currentPlaying.Value;

            if (Deleted(entity))
            {
                _currentPlaying = null;
            }
            else
            {
                return;
            }
        }

        PlayNextInQueue();
    }
}
