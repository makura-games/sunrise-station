using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Ghost.Components;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.TTS;

/// <summary>
/// Plays TTS audio in world
/// </summary>
// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _res = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IDependencyCollection _dependencyCollection = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private SharedTransformSystem _xformSystem = default!;

    private ISawmill _sawmill = default!;
    private static readonly MemoryContentRoot ContentRoot = new();
    private static readonly ResPath Prefix = ResPath.Root / "TTS";

    private float _volume;
    private float _radioVolume;
    private int _fileIdx;
    private bool _isQueueEnabled;
    private bool _ghostRadioEnabled;
    private bool _ttsClientEnable;
    private readonly Queue<QueuedTts> _ttsQueue = new();
    private (EntityUid Entity, AudioComponent Component)? _currentPlaying;
    private readonly Dictionary<TTSPlaybackGroup, (EntityUid Entity, AudioComponent Component)> _groupedPlaying = new();
    private static readonly AudioResource EmptyAudioResource = new();

    public sealed class QueuedTts(byte[] data, TtsType ttsType)
    {
        public byte[] Data = data;
        public TtsType TtsType = ttsType;
    }

    public enum TtsType
    {
        Voice,
        Radio
    }

    public override void Initialize()
    {
        _sawmill = Logger.GetSawmill("tts");
        _res.AddRoot(Prefix, ContentRoot);
        _cfg.OnValueChanged(SunriseCCVars.TTSVolume, OnTtsVolumeChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSRadioVolume, OnTtsRadioVolumeChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSClientEnabled, OnTtsClientEnabledChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSClientQueueEnabled, OnTTSQueueOptionChanged, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSRadioGhostEnabled, OnTtsRadioGhostChanged, true);
        SubscribeNetworkEvent<TtsSampleEvent>(OnTtsSample);
        SubscribeNetworkEvent<PlayTTSEvent>(OnPlayTTS);
        SubscribeNetworkEvent<StopTTSEvent>(OnStopTTS);
        SubscribeNetworkEvent<PlayMultiSpeakerTTSEvent>(OnPlayMultiSpeakerTTS);
        _netManager.Connected += OnConnected;
    }

    public override void Shutdown()
    {
        StopSample();
        base.Shutdown();
        _cfg.UnsubValueChanged(SunriseCCVars.TTSVolume, OnTtsVolumeChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSRadioVolume, OnTtsRadioVolumeChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSClientEnabled, OnTtsClientEnabledChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSClientQueueEnabled, OnTTSQueueOptionChanged);
        _cfg.UnsubValueChanged(SunriseCCVars.TTSRadioGhostEnabled, OnTtsRadioGhostChanged);

        ContentRoot.Clear();
        _currentPlaying = null;
        _groupedPlaying.Clear();
        _ttsQueue.Clear();
        _netManager.Connected -= OnConnected;

    }

    // Повторная симуляция тиков не должна ускорять таймеры интерфейса.
    private TimeSpan _nextSampleAt;
    public int SampleCooldownSeconds =>
        (int) Math.Ceiling(Math.Max(0, (_nextSampleAt - _timing.RealTime).TotalSeconds));

    private uint _sampleId;
    private Action<bool>? _sampleReady;
    private Action? _sampleEnded;
    private TimeSpan _sampleTimeoutAt;
    private float _sampleVolume;
    private EntityUid? _sampleEntity;

    public void RequestSample(TtsSampleSource source, string voice, float gain, Action<bool> ready, Action? ended = null)
    {
        if (TryBeginSample(gain, ready, ended, out var id))
            RaiseNetworkEvent(new RequestTtsSampleEvent(id, source, voice));
    }

    private bool TryBeginSample(float gain, Action<bool> ready, Action? ended, out uint id)
    {
        id = 0;
        var now = _timing.RealTime;
        if (now < _nextSampleAt)
            return false;

        _nextSampleAt = now + TimeSpan.FromSeconds(RequestTtsSampleEvent.CooldownSeconds);
        StopSample();
        _sampleReady = ready;
        _sampleEnded = ended;
        _sampleTimeoutAt = now + TimeSpan.FromSeconds(15);
        SetSampleGain(gain);
        id = ++_sampleId;
        return true;
    }

    public void SetSampleGain(float gain)
    {
        _sampleVolume = SharedAudioSystem.GainToVolume(gain);
        if (_sampleEntity is { } uid && Exists(uid))
            _audio.SetVolume(uid, _sampleVolume);
    }

    public void StopSample()
    {
        _sampleReady = null;
        if (_sampleEntity is { } uid && Exists(uid))
            _audio.Stop(uid);
        _sampleEntity = null;
        var ended = _sampleEnded;
        _sampleEnded = null;
        ended?.Invoke();
    }

    private void OnTtsSample(TtsSampleEvent ev)
    {
        if (_sampleReady == null || ev.Id != _sampleId)
            return;

        // Проверка использует громкость из окна и не занимает очередь сообщений гарнитуры.
        var sound = PlayTTSBytes(ev.Data, audioParams: AudioParams.Default.WithVolume(_sampleVolume), globally: true);
        _sampleEntity = sound?.Entity;
        FinishSampleRequest(sound != null);
    }

    private void FinishSampleRequest(bool success)
    {
        var ready = _sampleReady;
        _sampleReady = null;
        if (!success)
            StopSample();
        ready?.Invoke(success);
    }

    public void RequestPreviewTts(string voiceId)
    {
        if (TryBeginPreview(out var id))
            RaiseNetworkEvent(new RequestTtsSampleEvent(id, TtsSampleSource.Character, voiceId));
    }

    /// <summary>
    /// Начинает прослушивание, запрос на которое вызывающий код отправит сам, например через BUI.
    /// Сервер должен ответить <see cref="TtsSampleEvent"/> с полученным номером.
    /// </summary>
    public bool TryBeginPreview(out uint id)
    {
        id = 0;
        return _ttsClientEnable && _volume > 0f && TryBeginSample(_volume, static _ => { }, null, out id);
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
        if (_ttsQueue.Count == 0)
        {
            return;
        }

        var entry = _ttsQueue.Dequeue();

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
    }

    private void OnPlayTTS(PlayTTSEvent ev)
    {
        var volume = ev.IsRadio ? _radioVolume : _volume;

        if (ev.PlaybackGroup != TTSPlaybackGroup.None)
            StopTtsPlaybackGroup(ev.PlaybackGroup);

        if (volume == 0)
            return;

        if (ev.IsRadio)
        {
            var localEntity = _playerManager.LocalEntity;
            if (!_ghostRadioEnabled && localEntity.HasValue && HasComp<GhostComponent>(localEntity.Value))
                return;

            if (_isQueueEnabled && ev.PlaybackGroup == TTSPlaybackGroup.None)
            {
                var entry = new QueuedTts(ev.Data, TtsType.Radio);

                _ttsQueue.Enqueue(entry);
                return;
            }
        }

        volume = SharedAudioSystem.GainToVolume(volume * ev.VolumeModifier);

        var audioParams = AudioParams.Default.WithVolume(volume);

        var entity = GetEntity(ev.SourceUid);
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

    private (AudioResource Resource, ResPath FilePath)? AddTtsAudioResource(byte[] data)
    {
        if (data.Length == 0)
            return null;

        var filePath = new ResPath($"{_fileIdx}.ogg");
        try
        {
            ContentRoot.AddOrUpdateFile(filePath, data);
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Failed to add or update file: {ex.Message}");
            _fileIdx++;
            return null;
        }
        var res = new AudioResource();
        res.Load(_dependencyCollection, Prefix / filePath);
        _resourceCache.CacheResource(Prefix / filePath, res);
        return (res, filePath);
    }

    private (EntityUid Entity, AudioComponent Component)? PlayTTSResource(AudioResource res, ResPath filePath, EntityUid? sourceUid = null, AudioParams? audioParams = null, bool globally = false)
    {
        var finalParams = audioParams ?? AudioParams.Default;
        (EntityUid Entity, AudioComponent Component)? playing;
        if (globally)
        {
            playing = _audio.PlayGlobal(res.AudioStream, null, finalParams);
        }
        else
        {
            if (sourceUid != null)
            {
                playing = _audio.PlayEntity(res.AudioStream, sourceUid.Value, null, finalParams);
            }
            else
            {
                playing = _audio.PlayGlobal(res.AudioStream, null, finalParams);
            }
        }
        FinalizeTtsResource(filePath);
        return playing;
    }

    private (EntityUid Entity, AudioComponent Component)? PlayTTSResourceAtCoordinates(AudioResource res, EntityCoordinates coordinates, AudioParams? audioParams = null)
    {
        return _audio.PlayStatic(res.AudioStream, coordinates, null, audioParams);
    }

    private void FinalizeTtsResource(ResPath filePath)
    {
        RemoveFileCursed(filePath);
        _fileIdx++;
    }

    private void OnPlayMultiSpeakerTTS(PlayMultiSpeakerTTSEvent ev)
    {
        if (_volume == 0)
            return;

        var audioRes = AddTtsAudioResource(ev.SoundData);

        if (audioRes == null)
            return;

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

            PlayTTSResourceAtCoordinates(audioRes.Value.Resource, coordinates, audioParams);
        }

        FinalizeTtsResource(audioRes.Value.FilePath);
    }

    private (EntityUid Entity, AudioComponent Component)? PlayTTSBytes(byte[] data, EntityUid? sourceUid = null, AudioParams? audioParams = null, bool globally = false)
    {
        if (data.Length == 0)
            return null;

        // если sourceUid.Value.Id == 0 то значит эта сущность не прогружена на стороне клиента
        if (sourceUid is { Id: 0 } && !globally)
            return null;

        _sawmill.Debug($"Play TTS audio {data.Length} bytes from {sourceUid} entity");

        var audioRes = AddTtsAudioResource(data);
        if (audioRes == null)
            return null;

        return PlayTTSResource(audioRes.Value.Resource, audioRes.Value.FilePath, sourceUid, audioParams, globally);
    }

    private void RemoveFileCursed(ResPath resPath)
    {
        ContentRoot.RemoveFile(resPath);

        // Push old audio out of the cache to save memory. It is cursed, but should work.
        _resourceCache.CacheResource(Prefix / resPath, EmptyAudioResource);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_sampleReady != null && _timing.RealTime >= _sampleTimeoutAt)
            FinishSampleRequest(false);
        else if (_sampleEntity is { } sample && !Exists(sample))
            StopSample();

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
