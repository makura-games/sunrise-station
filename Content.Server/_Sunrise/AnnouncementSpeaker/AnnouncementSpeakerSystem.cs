using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Content.Server._Sunrise.TTS;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker;
using Content.Shared._Sunrise.AnnouncementSpeaker.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.AnnouncementSpeaker;

/// <summary>
/// Синтезирует и последовательно рассылает объявления по станциям, поддерживая актуальный список рабочих динамиков.
/// </summary>
public sealed partial class AnnouncementSpeakerSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audioSystem = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TTSSystem _ttsSystem = default!;

    private const int MaxQueuedAnnouncements = 32;

    private static readonly ProtoId<TTSVoicePrototype> FallbackVoice = "FatherGrigori";

    private readonly Dictionary<EntityUid, StationAnnouncementQueue> _stationQueues = new();
    private readonly List<EntityUid> _stationsToRemove = new();
    private readonly HashSet<MapId> _stationMaps = new();

    private int _announcementId;
    private bool _isEnabled;
    private string _announceEffect = string.Empty;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, SunriseCCVars.TTSEnabled, value => _isEnabled = value, true);
        Subs.CVar(_cfg, SunriseCCVars.TTSAnnounceEffect, value => _announceEffect = value, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent args)
    {
        _stationQueues.Clear();
        _stationsToRemove.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _stationsToRemove.Clear();
        foreach (var (station, state) in _stationQueues)
        {
            if (TerminatingOrDeleted(station))
            {
                _stationsToRemove.Add(station);
                continue;
            }

            ProcessStationQueue(station, state);
            if (state.CurrentEnd <= _timing.CurTime && state.Queue.Count == 0 && state.PendingSpeech == null)
                _stationsToRemove.Add(station);
        }

        foreach (var station in _stationsToRemove)
            _stationQueues.Remove(station);

        _stationsToRemove.Clear();
    }

    private void ProcessStationQueue(EntityUid station, StationAnnouncementQueue state)
    {
        if (_timing.CurTime < state.CurrentEnd)
        {
            if (_timing.CurTime >= state.NextSpeakerUpdate)
                UpdateSpeakers(station, state);
            return;
        }

        while (state.PendingSpeech != null || state.Queue.Count > 0)
        {
            var queued = state.PendingSpeech ?? state.Queue.Dequeue();
            state.PendingSpeech = null;
            TryResolveSignalDuration(queued.Signal, queued.SignalParams, out var validSignal, out var signalDuration);

            // Не задерживаем сирену ради синтеза. Речь остаётся первой даже при переполнении очереди.
            if (_isEnabled && !queued.Speech.IsCompleted)
            {
                state.PendingSpeech = queued.Signal == null ? queued : queued with { Signal = null };
                if (signalDuration <= TimeSpan.Zero)
                    return;
            }

            var speech = _isEnabled && queued.Speech.IsCompletedSuccessfully && state.PendingSpeech == null
                ? queued.Speech.GetAwaiter().GetResult()
                : null;
            var speechDuration = TimeSpan.Zero;
            if (speech is { Length: > 0 })
            {
                try
                {
                    speechDuration = StationAnnouncementAudioLoader.GetDuration(speech);
                    speech = StationAnnouncementAudioLoader.PrepareMono(speech);
                }
                catch (Exception e)
                {
                    Log.Warning($"Invalid announcement audio: {e.Message}");
                    speech = null;
                    speechDuration = TimeSpan.Zero;
                }
            }

            var duration = StationAnnouncementAudio.GetQueueDuration(signalDuration, speechDuration);
            if (duration <= TimeSpan.Zero)
                continue;

            var stationRecipients = GetStationRecipients(station, queued.Audience);
            if (stationRecipients.Count == 0 || GetStationSources(station) is not { Count: > 0 } sources)
            {
                state.PendingSpeech = null;
                continue;
            }

            if (state.PendingSpeech != null)
                duration += StationAnnouncementAudio.SignalPause;

            state.Audience = queued.Audience;
            var id = ++_announcementId;
            state.CurrentAnnouncementId = id;
            state.CurrentSources = sources;
            state.CurrentEnd = _timing.CurTime + duration;
            state.NextSpeakerUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.5);

            var netStation = GetNetEntity(station);
            if (speech is { Length: > 0 })
            {
                var ttsRecipients = _ttsSystem.FilterAnnouncementRecipients(stationRecipients);
                if (ttsRecipients.Count > 0)
                {
                    RaiseNetworkEvent(
                        new PlayStationAnnouncementEvent(id, sources, speech, validSignal, queued.SignalParams, netStation),
                        ttsRecipients);
                }

                if (validSignal != null)
                {
                    var signalOnlyRecipients = stationRecipients.Clone().RemovePlayers(ttsRecipients.Recipients);
                    if (signalOnlyRecipients.Count > 0)
                    {
                        RaiseNetworkEvent(
                            new PlayStationAnnouncementEvent(id, sources, null, validSignal, queued.SignalParams, netStation),
                            signalOnlyRecipients);
                    }
                }
            }
            else if (validSignal != null && stationRecipients.Count > 0)
            {
                RaiseNetworkEvent(
                    new PlayStationAnnouncementEvent(id, sources, null, validSignal, queued.SignalParams, netStation),
                    stationRecipients);
            }

            break;
        }
    }

    private bool TryResolveSignalDuration(
        ResolvedSoundSpecifier? signal,
        AudioParams signalParams,
        [NotNullWhen(true)] out ResolvedSoundSpecifier? validSignal,
        out TimeSpan duration)
    {
        validSignal = null;
        duration = TimeSpan.Zero;
        if (signal == null || ResolvedSoundSpecifier.IsNullOrEmpty(signal))
            return false;

        try
        {
            var path = _audioSystem.GetAudioPath(signal);
            if (string.IsNullOrWhiteSpace(path))
                return false;

            duration = StationAnnouncementAudio.GetPlaybackDuration(_audioSystem.GetAudioLength(signal), signalParams);
            validSignal = signal;
            return true;
        }
        catch (Exception e)
        {
            Log.Warning($"Invalid announcement signal audio: {e.Message}");
            return false;
        }
    }

    private void UpdateSpeakers(EntityUid station, StationAnnouncementQueue state)
    {
        state.NextSpeakerUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        var sources = GetStationSources(station);
        if (sources.Count == state.CurrentSources.Count)
        {
            var changed = false;
            for (var i = 0; i < sources.Count; i++)
            {
                if (sources[i] != state.CurrentSources[i])
                {
                    changed = true;
                    break;
                }
            }
            if (!changed)
                return;
        }

        state.CurrentSources = sources;
        var recipients = GetStationRecipients(station, state.Audience);
        if (recipients.Count > 0)
            RaiseNetworkEvent(new UpdateStationAnnouncementSpeakersEvent(state.CurrentAnnouncementId, sources), recipients);
    }

    private Filter GetStationRecipients(EntityUid station, HashSet<ICommonSession>? audience)
    {
        var filter = Filter.Empty();
        if (TerminatingOrDeleted(station) || !TryComp<StationDataComponent>(station, out var stationData))
            return filter;

        _stationMaps.Clear();
        foreach (var grid in stationData.Grids)
        {
            if (TryComp(grid, out TransformComponent? gridXform) && gridXform.MapID != MapId.Nullspace)
                _stationMaps.Add(gridXform.MapID);
        }

        foreach (var mapId in _stationMaps)
            filter.AddInMap(mapId, EntityManager);

        _stationMaps.Clear();
        if (audience != null)
            filter.RemoveWhere(session => !audience.Contains(session));

        return filter;
    }

    private List<StationAnnouncementSource> GetStationSources(EntityUid station)
    {
        var result = new List<StationAnnouncementSource>();
        if (TerminatingOrDeleted(station) || !TryComp<StationDataComponent>(station, out var stationData))
            return result;

        var grids = stationData.Grids;
        var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
        while (query.MoveNext(out var speaker, out var comp, out var xform))
        {
            if (xform.GridUid is not { } grid || !grids.Contains(grid) || !IsWorkingSpeaker(speaker, comp))
                continue;

            var coordinates = xform.ParentUid == grid
                ? xform.Coordinates
                : _xforms.ToCoordinates(grid, _xforms.GetMapCoordinates(speaker, xform));
            result.Add(new StationAnnouncementSource(GetNetEntity(speaker), GetNetCoordinates(coordinates), comp.VolumeModifier, comp.Range));
        }
        return result;
    }

    public bool DispatchAnnouncementToSpeakers(
        EntityUid station,
        string message,
        SoundSpecifier? announcementSound = null,
        string? announceVoice = null,
        bool playTts = true,
        Filter? recipients = null)
    {
        return DispatchAnnouncementToStations([station], message, announcementSound, announceVoice, playTts, recipients);
    }

    public void DispatchAnnouncementToAllStations(
        string message,
        SoundSpecifier? announcementSound = null,
        string? announceVoice = null,
        bool playTts = true,
        Filter? recipients = null)
    {
        var stations = new List<EntityUid>();
        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
            stations.Add(uid);
        DispatchAnnouncementToStations(stations, message, announcementSound, announceVoice, playTts, recipients);
    }

    private bool DispatchAnnouncementToStations(
        List<EntityUid> stations,
        string message,
        SoundSpecifier? announcementSound,
        string? announceVoice,
        bool playTts,
        Filter? recipients)
    {
        if (recipients is { Count: 0 })
            return false;

        // Один обход на всю рассылку. При воспроизведении заново проверяем питание и положение.
        var grids = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var component, out var xform))
        {
            if (xform.GridUid is { } grid && IsWorkingSpeaker(uid, component))
                grids.Add(grid);
        }

        stations.RemoveAll(station => !TryComp<StationDataComponent>(station, out var data) || !grids.Overlaps(data.Grids));
        if (stations.Count == 0)
            return false;

        TTSVoicePrototype? voice = null;
        var shouldSynthesize = _isEnabled &&
                               playTts &&
                               !string.IsNullOrWhiteSpace(message) &&
                               GetVoicePrototype(announceVoice ?? "Hanson", out voice);
        if (!shouldSynthesize && announcementSound == null)
            return false;

        var speech = shouldSynthesize ? GenerateTtsForAnnouncement(message, voice!) : Task.FromResult<byte[]?>(null);
        Enqueue(stations, announcementSound, speech, recipients);
        return true;
    }

    internal void Enqueue(
        List<EntityUid> stations,
        SoundSpecifier? announcementSound,
        Task<byte[]?> speech,
        Filter? recipients)
    {
        var signal = announcementSound != null ? _audioSystem.ResolveSound(announcementSound) : null;
        var parameters = (announcementSound?.Params ?? AudioParams.Default)
            .WithLoop(false).WithVariation(null);
        parameters = parameters.WithPitchScale(MathF.Max(0.01f, parameters.Pitch));
        var audience = recipients == null ? null : new HashSet<ICommonSession>(recipients.Recipients);

        foreach (var station in stations)
        {
            if (!_stationQueues.TryGetValue(station, out var queue))
            {
                queue = new StationAnnouncementQueue();
                _stationQueues[station] = queue;
            }

            if (queue.Queue.Count >= MaxQueuedAnnouncements)
                queue.Queue.Dequeue();
            queue.Queue.Enqueue(new QueuedAnnouncement(signal, parameters, speech, audience));
        }
    }

    private bool IsWorkingSpeaker(EntityUid uid, AnnouncementSpeakerComponent speaker)
    {
        return !TerminatingOrDeleted(uid) && speaker.Enabled && speaker.VolumeModifier > 0f && speaker.Range > 0f &&
               (!speaker.RequiresPower || (TryComp<ApcPowerReceiverComponent>(uid, out var power) && power.Powered));
    }

    private bool GetVoicePrototype(ProtoId<TTSVoicePrototype> voiceId, [NotNullWhen(true)] out TTSVoicePrototype? voicePrototype)
    {
        return ProtoMan.TryIndex(voiceId, out voicePrototype) || ProtoMan.TryIndex(FallbackVoice, out voicePrototype);
    }

    private async Task<byte[]?> GenerateTtsForAnnouncement(string text, TTSVoicePrototype voicePrototype)
    {
        try
        {
            return await _ttsSystem.GenerateTTS(text, voicePrototype, _announceEffect);
        }
        catch (Exception e)
        {
            Log.Error($"TTS System error in announcement generation: {e.Message}");
            return null;
        }
    }

    public Filter FilterByWorkingSpeakers(IEnumerable<ICommonSession> players)
    {
        var speakers = new List<(EntityCoordinates Coordinates, float Range)>();
        var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (IsWorkingSpeaker(uid, comp))
                speakers.Add((xform.Coordinates, comp.Range));
        }

        var recipients = Filter.Empty();
        foreach (var player in players)
        {
            if (player.AttachedEntity is not { Valid: true } entity || !TryComp(entity, out TransformComponent? listener))
                continue;

            foreach (var (coordinates, range) in speakers)
            {
                if (!listener.Coordinates.TryDistance(EntityManager, coordinates, out var distance) || distance > range)
                    continue;

                recipients.AddPlayer(player);
                break;
            }
        }

        return recipients;
    }

    private sealed class StationAnnouncementQueue
    {
        public readonly Queue<QueuedAnnouncement> Queue = new();
        public QueuedAnnouncement? PendingSpeech;
        public HashSet<ICommonSession>? Audience;
        public int CurrentAnnouncementId;
        public List<StationAnnouncementSource> CurrentSources = new();
        public TimeSpan CurrentEnd;
        public TimeSpan NextSpeakerUpdate;
    }

    private sealed record QueuedAnnouncement(
        ResolvedSoundSpecifier? Signal,
        AudioParams SignalParams,
        Task<byte[]?> Speech,
        HashSet<ICommonSession>? Audience);
}
