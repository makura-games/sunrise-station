using System.IO;
using System.Numerics;
using Content.Client._Sunrise.Audio;
using Content.Shared._Sunrise.AnnouncementSpeaker;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Robust.Client.Audio;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.AnnouncementSpeaker;

/// <summary>
/// Последовательно воспроизводит сигнал и речь через наиболее слышимый динамик для каждой станции.
/// При переходе между динамиками две синхронные копии кратко смешиваются с линейными весами.
/// </summary>
public sealed partial class StationAnnouncementSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AudioModifierSystem _audioModifiers = default!;
    [Dependency] private IAudioManager _audioManager = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly Dictionary<NetEntity, StationPlayback> _playbacks = new();
    private readonly List<NetEntity> _idlePlaybacks = new();
    private readonly List<OwnedBuffer> _retiredBuffers = new();
    private readonly Dictionary<ResPath, AudioStream> _cachedMonoSignals = new();

    private float _speechVolume;
    private bool _enabled;
    private bool _serverEnabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, SunriseCCVars.TTSAnnounceVolume, value => _speechVolume = value, true);
        Subs.CVar(_cfg, SunriseCCVars.TTSClientEnabled, value =>
        {
            _enabled = value;
            if (!value)
                StopSpeechOnly();
        }, true);
        Subs.CVar(_cfg, SunriseCCVars.TTSEnabled, value =>
        {
            _serverEnabled = value;
            if (!value)
                StopSpeechOnly();
        }, true);
        SubscribeNetworkEvent<PlayStationAnnouncementEvent>(OnAnnouncement);
        SubscribeNetworkEvent<UpdateStationAnnouncementSpeakersEvent>(OnSpeakersChanged);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Reset());
        _net.Disconnect += OnDisconnected;
    }

    public override void Shutdown()
    {
        _net.Disconnect -= OnDisconnected;
        Reset();
        // При завершении системы следующего кадра уже не будет: сначала удаляем источники, затем буферы.
        foreach (var buffer in _retiredBuffers)
        {
            foreach (var entity in buffer.Entities)
            {
                if (!Deleted(entity))
                    Del(entity);
            }
            buffer.Stream.Dispose();
        }
        _retiredBuffers.Clear();

        foreach (var stream in _cachedMonoSignals.Values)
            stream.Dispose();
        _cachedMonoSignals.Clear();

        base.Shutdown();
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        Reset();
    }

    private void OnAnnouncement(PlayStationAnnouncementEvent ev)
    {
        var key = ev.Station ?? NetEntity.Invalid;
        if (!_playbacks.TryGetValue(key, out var playback))
        {
            playback = new StationPlayback();
            _playbacks[key] = playback;
        }

        if (playback.Queue.Count >= 32)
            playback.Queue.Dequeue();
        playback.Queue.Enqueue(new PendingAnnouncement(ev));
    }

    private void OnSpeakersChanged(UpdateStationAnnouncementSpeakersEvent ev)
    {
        foreach (var playback in _playbacks.Values)
        {
            if (playback.Current?.Data.Id == ev.Id)
            {
                playback.Current.Speakers = ev.Speakers;
                if (playback.SignalTrack != null)
                {
                    playback.SignalTrack.Speakers = ev.Speakers;
                    playback.SignalTrack.NextSelection = TimeSpan.Zero;
                }
                if (playback.SpeechTrack != null)
                {
                    playback.SpeechTrack.Speakers = ev.Speakers;
                    playback.SpeechTrack.NextSelection = TimeSpan.Zero;
                }
            }

            if (playback.BackgroundSignal?.AnnouncementId == ev.Id)
            {
                playback.BackgroundSignal.Speakers = ev.Speakers;
                playback.BackgroundSignal.NextSelection = TimeSpan.Zero;
            }

            foreach (var pending in playback.Queue)
            {
                if (pending.Data.Id == ev.Id)
                    pending.Speakers = ev.Speakers;
            }
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        DisposeRetiredBuffers();

        _idlePlaybacks.Clear();
        foreach (var (station, playback) in _playbacks)
        {
            UpdatePlayback(playback, frameTime);
            if (playback.Current == null && playback.Queue.Count == 0 && playback.BackgroundSignal == null)
                _idlePlaybacks.Add(station);
        }

        foreach (var station in _idlePlaybacks)
            _playbacks.Remove(station);
        _idlePlaybacks.Clear();
    }

    private void UpdatePlayback(StationPlayback playback, float frameTime)
    {
        if (playback.BackgroundSignal is { } bg)
        {
            var bgElapsed = _timing.RealTime - bg.StartedAt;
            if (!AnnouncementPlayback.IsSignalActive(bgElapsed, bg.Stream.Length) && !HasPlayingStreams(bg))
            {
                StopTrack(bg);
                playback.BackgroundSignal = null;
            }
            else
            {
                UpdateActiveTrack(bg, frameTime);
            }
        }

        if (playback.Current == null && !StartNext(playback))
            return;

        var elapsed = _timing.RealTime - playback.Started;
        var phase = AnnouncementPlayback.GetPhase(elapsed, playback.SignalDuration, playback.SpeechDuration);

        if (playback.Phase == AnnouncementPhase.Signal && phase != AnnouncementPhase.Signal)
        {
            if (playback.SignalTrack != null && HasPlayingStreams(playback.SignalTrack))
            {
                phase = AnnouncementPhase.Signal;
            }
            else if (playback.SpeechDuration > TimeSpan.Zero)
            {
                // Пауза начинается после фактического завершения сигнала, в том числе при Doppler.
                playback.Started = _timing.RealTime - playback.SignalDuration;
                phase = AnnouncementPhase.Pause;
            }
            else
            {
                phase = AnnouncementPhase.Finished;
            }
        }
        else if (playback.Phase == AnnouncementPhase.Speech && phase == AnnouncementPhase.Finished &&
                 playback.SpeechTrack != null && HasPlayingStreams(playback.SpeechTrack))
        {
            phase = AnnouncementPhase.Speech;
        }

        if (phase != playback.Phase)
        {
            if (playback.Phase == AnnouncementPhase.Signal && playback.SignalTrack != null)
            {
                StopTrack(playback.SignalTrack);
                playback.SignalTrack = null;
            }

            if (phase == AnnouncementPhase.Speech && playback.SpeechTrack != null)
            {
                playback.SpeechTrack.StartedAt = _timing.RealTime;
                playback.SpeechTrack.NextSelection = TimeSpan.Zero;
            }

            playback.Phase = phase;
        }

        if (phase == AnnouncementPhase.Finished)
        {
            if (playback.SignalTrack is { } activeSignal &&
                (AnnouncementPlayback.IsSignalActive(elapsed, playback.SignalDuration) || HasPlayingStreams(activeSignal)))
            {
                playback.BackgroundSignal = activeSignal;
                playback.SignalTrack = null;
            }

            FinishCurrent(playback);
            return;
        }

        if (playback.SignalTrack is { } signalTrack)
        {
            if (AnnouncementPlayback.IsSignalActive(elapsed, playback.SignalDuration) || HasPlayingStreams(signalTrack))
            {
                UpdateActiveTrack(signalTrack, frameTime);
            }
            else
            {
                StopTrack(signalTrack);
                playback.SignalTrack = null;
            }
        }

        if (phase == AnnouncementPhase.Speech && playback.SpeechTrack is { } speechTrack)
        {
            UpdateActiveTrack(speechTrack, frameTime);
        }
    }

    private void UpdateActiveTrack(SpeakerTrack track, float frameTime)
    {
        if (_timing.RealTime >= track.NextSelection)
        {
            SelectSpeaker(track);
            track.NextSelection = _timing.RealTime + TimeSpan.FromSeconds(0.15);
        }

        UpdateTrackStreams(track, frameTime);
    }

    private bool StartNext(StationPlayback playback)
    {
        while (playback.Queue.TryDequeue(out var pending))
        {
            playback.Current = pending;
            AudioStream? signalStream = null;
            var signalPositional = true;
            var signalDuration = TimeSpan.Zero;
            OwnedBuffer? speechBuffer = null;
            var speechDuration = TimeSpan.Zero;

            try
            {
                if (pending.Data.Signal != null)
                {
                    (signalStream, signalPositional) = ResolveSignalStream(pending.Data.Signal);
                    signalDuration = StationAnnouncementAudio.GetPlaybackDuration(signalStream.Length, pending.Data.SignalParams);
                }

                if (_enabled && _serverEnabled && pending.Speech is { Length: > 0 } speech)
                {
                    speechBuffer = LoadMono(speech);
                    speechDuration = speechBuffer.Stream.Length;
                }
            }
            catch (Exception e)
            {
                Logger.Warning($"Failed to load station announcement audio: {e.Message}");
                if (speechBuffer != null)
                    _retiredBuffers.Add(speechBuffer);
                playback.Current = null;
                continue;
            }

            pending.Speech = null;

            if (signalDuration <= TimeSpan.Zero && speechDuration <= TimeSpan.Zero)
            {
                if (speechBuffer != null)
                    _retiredBuffers.Add(speechBuffer);
                playback.Current = null;
                continue;
            }

            var now = _timing.RealTime;
            if (signalStream != null && signalDuration > TimeSpan.Zero)
            {
                if (playback.BackgroundSignal != null)
                {
                    StopTrack(playback.BackgroundSignal);
                    playback.BackgroundSignal = null;
                }

                playback.SignalTrack = new SpeakerTrack(
                    pending.Data.Id,
                    signalStream,
                    pending.Data.SignalParams,
                    pending.Speakers,
                    signalPositional,
                    isSpeech: false,
                    ownedBuffer: null,
                    startedAt: now);
            }

            if (speechBuffer != null && speechDuration > TimeSpan.Zero)
            {
                playback.SpeechBuffer = speechBuffer;
                playback.SpeechTrack = new SpeakerTrack(
                    pending.Data.Id,
                    speechBuffer.Stream,
                    AudioParams.Default,
                    pending.Speakers,
                    isPositional: true,
                    isSpeech: true,
                    ownedBuffer: speechBuffer,
                    startedAt: now);
            }

            playback.SignalDuration = signalDuration;
            playback.SpeechDuration = speechDuration;
            playback.Started = now;
            playback.Phase = AnnouncementPhase.Finished;
            return true;
        }
        return false;
    }

    private (AudioStream Stream, bool IsPositional) ResolveSignalStream(ResolvedSoundSpecifier signal)
    {
        var path = _audio.GetAudioPath(signal);
        var resPath = new ResPath(path);
        if (_cachedMonoSignals.TryGetValue(resPath, out var cached))
            return (cached, true);

        var baseStream = _cache.GetResource<AudioResource>(path).AudioStream;
        if (baseStream.ChannelCount == 1)
            return (baseStream, true);

        if (_resources.TryContentFileRead(resPath, out var fileStream))
        {
            using (fileStream)
            {
                var data = fileStream.CopyToArray();
                if (StationAnnouncementWave.IsWav(data))
                {
                    var (samples, sampleRate) = StationAnnouncementWave.DecodeMono(data);
                    var mono = _audioManager.LoadAudioRaw(samples, 1, sampleRate, path);
                    _cachedMonoSignals[resPath] = mono;
                    return (mono, true);
                }
            }
        }

        return (baseStream, false);
    }

    private OwnedBuffer LoadMono(byte[] data)
    {
        using var input = new MemoryStream(data);
        var stream = StationAnnouncementWave.IsWav(data)
            ? _audioManager.LoadAudioWav(input)
            : _audioManager.LoadAudioOggVorbis(input);
        if (stream.ChannelCount != 1)
        {
            stream.Dispose();
            throw new InvalidDataException("Station announcement audio must be mono.");
        }
        return new OwnedBuffer(stream);
    }

    private bool TryGetCoordinates(StationAnnouncementSource source, out EntityCoordinates coordinates)
    {
        // Загруженный динамик даёт точную позицию, а координаты грида работают и вне PVS.
        if (TryGetEntity(source.Speaker, out var speaker) && !TerminatingOrDeleted(speaker.Value) &&
            _xformQuery.TryGetComponent(speaker.Value, out var speakerTransform) && speakerTransform.MapID != MapId.Nullspace)
        {
            coordinates = new EntityCoordinates(speaker.Value, Vector2.Zero);
            return true;
        }

        if (TryGetEntity(source.Coordinates.NetEntity, out var grid) && !TerminatingOrDeleted(grid.Value) &&
            _xformQuery.TryGetComponent(grid.Value, out var gridTransform) && gridTransform.MapID != MapId.Nullspace)
        {
            coordinates = new EntityCoordinates(grid.Value, source.Coordinates.Position);
            return true;
        }

        coordinates = default;
        return false;
    }

    private void SelectSpeaker(SpeakerTrack track)
    {
        var selectedExists = false;
        foreach (var stream in track.Streams)
        {
            if (stream.Speaker.Speaker == track.Selected && !TerminatingOrDeleted(stream.Audio))
                selectedExists = true;
        }
        if (!selectedExists)
            track.Selected = null;

        var listener = _audio.GetListenerCoordinates();
        StationAnnouncementSource? best = null;
        var bestScore = 0f;
        var currentScore = 0f;
        foreach (var source in track.Speakers)
        {
            if (source.VolumeModifier <= 0f || source.Range <= 0f || !TryGetCoordinates(source, out var coordinates))
                continue;
            var map = _xforms.ToMapCoordinates(coordinates);
            if (map.MapId != listener.MapId)
                continue;
            var delta = map.Position - listener.Position;
            var distance = delta.Length();
            if (distance > source.Range)
                continue;

            TryGetEntity(source.Speaker, out var ignored);
            var occlusion = _audio.GetOcclusion(listener, delta, distance, ignored);
            var score = AnnouncementPlayback.GetAudibility(_audio.GetAudioDistance(distance), source.VolumeModifier, occlusion);
            if (track.Selected == source.Speaker)
                currentScore = score;
            if (score > bestScore)
            {
                best = source;
                bestScore = score;
            }
        }

        if (best == null)
        {
            track.Selected = null;
            return;
        }

        if (track.Selected != null)
        {
            // Если выбранный динамик стал неслышим или пропал из списка, сразу начинаем его затухание.
            if (currentScore <= 0f)
                track.Selected = null;
            else if (!AnnouncementPlayback.ShouldSwitch(currentScore, bestScore))
                return;
        }

        foreach (var stream in track.Streams)
        {
            if (stream.Speaker.Speaker == best.Value.Speaker)
            {
                track.Selected = best.Value.Speaker;
                return;
            }
        }

        // Третий источник ждёт завершения текущего перехода, чтобы копии записи не накапливались.
        if (track.Streams.Count >= 2 || !TryGetCoordinates(best.Value, out var target))
            return;

        var offset = track.Params.PlayOffsetSeconds + (float) (_timing.RealTime - track.StartedAt).TotalSeconds * track.Params.Pitch;
        // Движение слушателя и грида меняет скорость OpenAL через Doppler: сверяем переход с живым курсором.
        foreach (var stream in track.Streams)
        {
            if (!TerminatingOrDeleted(stream.Audio) && stream.Audio.Comp.Playing)
            {
                offset = stream.Audio.Comp.PlaybackPosition;
                break;
            }
        }
        if (offset >= track.Stream.Length.TotalSeconds)
            return;

        (EntityUid Entity, AudioComponent Component)? playing;
        if (track.IsPositional)
        {
            playing = _audio.PlayStatic(track.Stream, target, null, track.Params
                .WithVolume(float.NegativeInfinity).WithMaxDistance(best.Value.Range).WithPlayOffset(offset));
        }
        else
        {
            playing = _audio.PlayGlobal(track.Stream, null, track.Params
                .WithVolume(float.NegativeInfinity).WithPlayOffset(offset));
            if (playing != null)
                _audioModifiers.MarkIgnored(playing.Value.Entity, AudioModifierScope.Global);
        }

        if (playing == null)
            return;

        var weight = track.Streams.Count == 0 ? 1f : 1f - track.Streams[0].Weight;
        track.Streams.Add(new SpeakerStream(best.Value, (playing.Value.Entity, playing.Value.Component), weight));
        track.OwnedBuffer?.Entities.Add(playing.Value.Entity);
        track.Selected = best.Value.Speaker;
    }

    private void UpdateTrackStreams(SpeakerTrack track, float frameTime)
    {
        var listener = track.IsPositional ? default : _audio.GetListenerCoordinates();
        for (var i = track.Streams.Count - 1; i >= 0; i--)
        {
            var stream = track.Streams[i];
            if (TerminatingOrDeleted(stream.Audio))
            {
                if (track.Selected == stream.Speaker.Speaker)
                    track.Selected = null;
                track.Streams.RemoveAt(i);
                track.NextSelection = TimeSpan.Zero;
                continue;
            }

            var selected = stream.Speaker.Speaker == track.Selected;
            stream.Weight = AnnouncementPlayback.Fade(stream.Weight, selected, frameTime);
            if (!selected && stream.Weight <= 0f)
            {
                StopStream(stream);
                track.Streams.RemoveAt(i);
                track.NextSelection = TimeSpan.Zero;
                continue;
            }

            foreach (var source in track.Speakers)
            {
                if (source.Speaker == stream.Speaker.Speaker)
                {
                    stream.Speaker = source;
                    break;
                }
            }

            var gain = stream.Speaker.VolumeModifier * stream.Weight;
            if (track.IsSpeech)
                gain *= _speechVolume;

            if (track.IsPositional)
            {
                if (TryGetCoordinates(stream.Speaker, out var coordinates))
                    _xforms.SetCoordinates(stream.Audio, coordinates);

                IAudioSource spatialSource = stream.Audio.Comp;
                spatialSource.MaxDistance = _audio.GetAudioDistance(stream.Speaker.Range);
                // У локального потока синхронизируем радиус отсечения; в AudioSystem нет сеттера MaxDistance.
#pragma warning disable RA0002
                stream.Audio.Comp.Params = stream.Audio.Comp.Params.WithMaxDistance(stream.Speaker.Range);
#pragma warning restore RA0002
                _audio.SetVolume(stream.Audio, track.Params.Volume + SharedAudioSystem.GainToVolume(gain), stream.Audio.Comp);
            }
            else
            {
                if (!TryGetCoordinates(stream.Speaker, out var coordinates))
                {
                    _audio.SetVolume(stream.Audio, float.NegativeInfinity, stream.Audio.Comp);
                    continue;
                }

                var map = _xforms.ToMapCoordinates(coordinates);
                if (map.MapId != listener.MapId)
                {
                    _audio.SetVolume(stream.Audio, float.NegativeInfinity, stream.Audio.Comp);
                    continue;
                }

                var delta = map.Position - listener.Position;
                var distance = delta.Length();
                if (distance > stream.Speaker.Range)
                {
                    _audio.SetVolume(stream.Audio, float.NegativeInfinity, stream.Audio.Comp);
                    continue;
                }

                TryGetEntity(stream.Speaker.Speaker, out var ignored);
                var occlusion = _audio.GetOcclusion(listener, delta, distance, ignored);
                var attenuation = AnnouncementPlayback.GetAttenuation(
                    _audio.GetAudioDistance(distance),
                    track.Params.RolloffFactor,
                    _audio.GetAudioDistance(track.Params.ReferenceDistance),
                    _audio.GetAudioDistance(stream.Speaker.Range));
                var worldGain = _audioModifiers.CurrentSnapshot.World.Gain;
                var totalGain = gain * attenuation * worldGain;
                _audio.SetVolume(stream.Audio, track.Params.Volume + SharedAudioSystem.GainToVolume(totalGain), stream.Audio.Comp);
                stream.Audio.Comp.Occlusion = occlusion;
            }
        }
    }

    private bool HasPlayingStreams(SpeakerTrack track)
    {
        // Doppler может задержать завершение; ограничиваем ожидание зависшего источника.
        var duration = StationAnnouncementAudio.GetPlaybackDuration(track.Stream.Length, track.Params);
        if (_timing.RealTime - track.StartedAt > duration + TimeSpan.FromSeconds(5))
            return false;

        foreach (var stream in track.Streams)
        {
            if (!TerminatingOrDeleted(stream.Audio) && stream.Audio.Comp.Playing)
                return true;
        }
        return false;
    }

    private void StopStream(SpeakerStream stream)
    {
        if (TerminatingOrDeleted(stream.Audio))
            return;
        // Stop удаляет аудиосущность отложенно: заглушаем её сразу, до запуска следующей фазы.
        _audio.SetVolume(stream.Audio, float.NegativeInfinity, stream.Audio.Comp);
        _audio.Stop(stream.Audio, stream.Audio.Comp);
    }

    private void StopTrack(SpeakerTrack? track)
    {
        if (track == null)
            return;

        foreach (var stream in track.Streams)
            StopStream(stream);
        track.Streams.Clear();
        track.Selected = null;
    }

    private void StopSpeechOnly()
    {
        foreach (var playback in _playbacks.Values)
        {
            StopTrack(playback.SpeechTrack);
            playback.SpeechTrack = null;
            if (playback.SpeechBuffer != null)
            {
                _retiredBuffers.Add(playback.SpeechBuffer);
                playback.SpeechBuffer = null;
            }

            playback.SpeechDuration = TimeSpan.Zero;
            if (playback.Phase == AnnouncementPhase.Speech ||
                (playback.Phase == AnnouncementPhase.Pause && playback.SignalTrack == null))
            {
                if (playback.SignalTrack is { } activeSignal)
                {
                    var elapsed = _timing.RealTime - playback.Started;
                    if (AnnouncementPlayback.IsSignalActive(elapsed, playback.SignalDuration) || HasPlayingStreams(activeSignal))
                    {
                        playback.BackgroundSignal = activeSignal;
                        playback.SignalTrack = null;
                    }
                }

                FinishCurrent(playback);
            }
        }
    }

    private void FinishCurrent(StationPlayback playback)
    {
        StopTrack(playback.SignalTrack);
        StopTrack(playback.SpeechTrack);
        playback.SignalTrack = null;
        playback.SpeechTrack = null;
        if (playback.SpeechBuffer != null)
            _retiredBuffers.Add(playback.SpeechBuffer);
        playback.SpeechBuffer = null;
        playback.SignalDuration = TimeSpan.Zero;
        playback.SpeechDuration = TimeSpan.Zero;
        playback.Current = null;
        playback.Phase = AnnouncementPhase.Finished;
    }

    private void Reset()
    {
        foreach (var playback in _playbacks.Values)
        {
            StopTrack(playback.BackgroundSignal);
            playback.BackgroundSignal = null;
            FinishCurrent(playback);
            playback.Queue.Clear();
        }
        _playbacks.Clear();
        _idlePlaybacks.Clear();
    }

    private void DisposeRetiredBuffers()
    {
        for (var i = _retiredBuffers.Count - 1; i >= 0; i--)
        {
            var buffer = _retiredBuffers[i];
            var deleted = true;
            foreach (var entity in buffer.Entities)
            {
                if (!Deleted(entity))
                {
                    deleted = false;
                    break;
                }
            }
            if (!deleted)
                continue;
            buffer.Stream.Dispose();
            _retiredBuffers.RemoveAt(i);
        }
    }

    private sealed class StationPlayback
    {
        public readonly Queue<PendingAnnouncement> Queue = new();
        public PendingAnnouncement? Current;
        public SpeakerTrack? SignalTrack;
        public SpeakerTrack? SpeechTrack;
        public SpeakerTrack? BackgroundSignal;
        public OwnedBuffer? SpeechBuffer;
        public TimeSpan SignalDuration;
        public TimeSpan SpeechDuration;
        public TimeSpan Started;
        public AnnouncementPhase Phase = AnnouncementPhase.Finished;
    }

    private sealed class SpeakerTrack(
        int announcementId,
        AudioStream stream,
        AudioParams parameters,
        List<StationAnnouncementSource> speakers,
        bool isPositional,
        bool isSpeech,
        OwnedBuffer? ownedBuffer,
        TimeSpan startedAt)
    {
        public readonly int AnnouncementId = announcementId;
        public readonly AudioStream Stream = stream;
        public readonly AudioParams Params = parameters;
        public readonly bool IsPositional = isPositional;
        public readonly bool IsSpeech = isSpeech;
        public readonly OwnedBuffer? OwnedBuffer = ownedBuffer;
        public readonly List<SpeakerStream> Streams = new(2);
        public List<StationAnnouncementSource> Speakers = speakers;
        public TimeSpan StartedAt = startedAt;
        public TimeSpan NextSelection;
        public NetEntity? Selected;
    }

    private sealed class PendingAnnouncement(PlayStationAnnouncementEvent data)
    {
        public readonly PlayStationAnnouncementEvent Data = new(data.Id, data.Speakers, null, data.Signal, data.SignalParams, data.Station);
        public byte[]? Speech = data.Speech;
        public List<StationAnnouncementSource> Speakers = data.Speakers;
    }

    private sealed class OwnedBuffer(AudioStream stream)
    {
        public readonly AudioStream Stream = stream;
        public readonly List<EntityUid> Entities = new();
    }

    private sealed class SpeakerStream(StationAnnouncementSource speaker, Entity<AudioComponent> audio, float weight)
    {
        public StationAnnouncementSource Speaker = speaker;
        public readonly Entity<AudioComponent> Audio = audio;
        public float Weight = weight;
    }
}
