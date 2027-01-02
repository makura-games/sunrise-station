using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._Sunrise.AnnouncementSpeaker;
using Content.Server.Chat.Systems;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Radio.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Shared.Chat;
using Content.Server._Sunrise.Schizophrenia;

namespace Content.Server._Sunrise.TTS;

// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private TTSManager _ttsManager = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private IRobustRandom _rng = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private SharedAudioSystem _audioSystem = default!;
    [Dependency] private AnnouncementSpeakerSystem _announcementSpeakerSystem = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private SchizophreniaSystem _schizophrenia = default!;

    private readonly List<string> _sampleText =
        new()
        {
            "Съешь же ещё этих мягких французских булок, да выпей чаю.",
            "Клоун, прекрати разбрасывать банановые кожурки офицерам под ноги!",
            "Капитан, вы уверены что хотите назначить клоуна на должность главы персонала?",
            "Эс Бэ! Тут человек в сером костюме, с тулбоксом и в маске! Помогите!!",
            "Учёные, тут странная аномалия в баре! Она уже съела мима!",
            "Я надеюсь что инженеры внимательно следят за сингулярностью...",
            "Вы слышали эти странные крики в техах? Мне кажется туда ходить небезопасно.",
            "Вы не видели Гамлета? Мне кажется он забегал к вам на кухню.",
            "Здесь есть доктор? Человек умирает от отравленного пончика! Нужна помощь!",
            "Вам нужно согласие и печать квартирмейстера, если вы хотите сделать заказ на партию дробовиков.",
            "Возле эвакуационного шаттла разгерметизация! Инженеры, нам срочно нужна ваша помощь!",
            "Бармен, налей мне самого крепкого вина, которое есть в твоих запасах!"
        };


    private const int MaxMessageChars = 100 * 2; // same as SingleBubbleCharLimit * 2
    private bool _isEnabled;
    private string _defaultAnnounceVoice = "Hanson";
    private readonly HashSet<ICommonSession> _ignoredRecipients = new();
    private const float AnnouncementTtsVolumeModifier = 0.68f; // громкость объявлений в динамиках по сравнению с обычной речью
    private const int MaxAnnouncementTtsSources = 4;
    private const int WhisperVoiceRangeSquared = 3;
    private const float WhisperVoiceVolumeModifier = 0.6f; // how far whisper goes in world units
    private string _radioEffect = string.Empty;

    public override void Initialize()
    {
        _cfg.OnValueChanged(SunriseCCVars.TTSEnabled, v => _isEnabled = v, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSRadioEffect, OnRadioEffectChanged, true);

        SubscribeLocalEvent<TransformSpeechEvent>(OnTransformSpeech);
        SubscribeLocalEvent<TTSComponent, EntitySpokeEvent>(OnEntitySpoke);
        SubscribeLocalEvent<RadioSpokeEvent>(OnRadioReceiveEvent);
        SubscribeLocalEvent<CollectiveMindSpokeEvent>(OnCollectiveMindSpokeEvent);
        SubscribeLocalEvent<AnnouncementSpeakerEvent>(OnAnnouncementSpeaker);

        SubscribeNetworkEvent<RequestPreviewTTSEvent>(OnRequestPreviewTTS);
        SubscribeNetworkEvent<ClientOptionTTSEvent>(OnClientOptionTTS);

        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        _ignoredRecipients.Clear();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        // Клиент заново присылает настройку при каждом подключении.
        if (args.NewStatus == SessionStatus.Disconnected)
            _ignoredRecipients.Remove(args.Session);
    }

    private void OnRadioEffectChanged(string value)
    {
        _radioEffect = value;
    }

    private async void OnRequestPreviewTTS(RequestPreviewTTSEvent ev, EntitySessionEventArgs args)
    {
        if (!_isEnabled ||
            !ProtoMan.TryIndex<TTSVoicePrototype>(ev.VoiceId, out var protoVoice))
            return;

        var previewText = _rng.Pick(_sampleText);
        var soundData = await GenerateTTS(previewText, protoVoice);
        if (soundData is null)
            return;

        RaiseNetworkEvent(new PlayTTSEvent(soundData), Filter.SinglePlayer(args.SenderSession));
    }

    private void OnClientOptionTTS(ClientOptionTTSEvent ev, EntitySessionEventArgs args)
    {
        if (ev.Enabled)
            _ignoredRecipients.Remove(args.SenderSession);
        else
            _ignoredRecipients.Add(args.SenderSession);
    }

    private void OnRadioReceiveEvent(RadioSpokeEvent args)
    {
        if (!_isEnabled || args.Message.Length > MaxMessageChars)
            return;

        if (!TryComp(args.Source, out TTSComponent? senderComponent))
            return;

        var voiceId = senderComponent.VoicePrototypeId;
        if (voiceId == null || string.IsNullOrWhiteSpace(voiceId.Value))
            return;

        var voiceEv = new TransformSpeakerVoiceEvent(args.Source, voiceId.Value);
        RaiseLocalEvent(args.Source, voiceEv);
        voiceId = voiceEv.VoiceId;

        if (!GetVoicePrototype(voiceId, out var protoVoice))
        {
            return;
        }

        var accentEvent = new TTSSanitizeEvent(args.Message);
        RaiseLocalEvent(args.Source, accentEvent);
        var message = accentEvent.Text;

        HandleRadio(args.Receivers, message, protoVoice, args.ChannelId, voiceEv.Effect, args.Source);
    }

    private async void OnCollectiveMindSpokeEvent(CollectiveMindSpokeEvent args)
    {
        if (!_isEnabled || args.Message.Length > MaxMessageChars)
            return;

        // Get the collective mind prototype to use its voice
        if (!ProtoMan.TryIndex<CollectiveMindPrototype>(args.CollectiveMindId, out var collectiveMindProto))
            return;

        var voiceId = collectiveMindProto.VoiceId;
        if (voiceId == null || string.IsNullOrWhiteSpace(voiceId.Value))
            return;

        if (!GetVoicePrototype(voiceId, out var protoVoice))
        {
            return;
        }

        var accentEvent = new TTSSanitizeEvent(args.Message);
        RaiseLocalEvent(args.Source, accentEvent);
        var message = accentEvent.Text;

        var soundData = await GenerateTTS(message, protoVoice);
        if (soundData is null)
            return;

        var recipients = Filter.Entities(args.Receivers.ToArray())
            .RemovePlayers(_ignoredRecipients)
            .RemoveWhereAttachedEntity(ent => _schizophrenia.IsHumansMutedForListener(ent, args.Source));
        RaiseNetworkEvent(new PlayTTSEvent(soundData, null, false), recipients);
    }

    private bool GetVoicePrototype(ProtoId<TTSVoicePrototype>? voiceId, [NotNullWhen(true)] out TTSVoicePrototype? voicePrototype)
    {
        if (!ProtoMan.TryIndex(voiceId, out voicePrototype))
        {
            return ProtoMan.TryIndex(_defaultAnnounceVoice, out voicePrototype);
        }

        return true;
    }

    /// <summary>
    /// Handles station-wide announcements by finding all speakers on the station and playing the announcement through them.
    /// </summary>
    private void OnAnnouncementSpeaker(ref AnnouncementSpeakerEvent ev)
    {
        // Find all speakers on the station
        var speakers = _announcementSpeakerSystem.GetStationSpeakers(ev.Station);

        if (speakers.Count == 0)
        {
            // Fallback: If no speakers are found, log a warning
            // In the future, this could send to a single communications console or similar
            Logger.Warning($"No announcement speakers found on station {ToPrettyString(ev.Station)}. Announcement not played: {ev.Message}");
            return;
        }

        // Play announcement sound via PVS for each speaker on server side
        if (ev.AnnouncementSound != null)
        {
            foreach (var speaker in speakers)
            {
                if (!TryComp<AnnouncementSpeakerComponent>(speaker, out var speakerComp))
                    continue;

                // Check if speaker is enabled and has power
                if (!speakerComp.Enabled)
                    continue;

                if (speakerComp.RequiresPower)
                {
                    if (!TryComp<ApcPowerReceiverComponent>(speaker, out var powerReceiver) || !powerReceiver.Powered)
                        continue;
                }

                // Play announcement sound via PVS from this speaker
                var audioParams = (ev.AnnouncementSoundParams ?? AudioParams.Default).WithMaxDistance(speakerComp.Range);

                if (speakerComp.VolumeModifier <= 0f)
                    audioParams = audioParams.WithVolume(float.NegativeInfinity);

                else if (speakerComp.VolumeModifier != 1f)
                    audioParams = audioParams.AddVolume(SharedAudioSystem.GainToVolume(speakerComp.VolumeModifier));

                _audioSystem.PlayPvs(ev.AnnouncementSound, speaker, audioParams);
            }
        }

        if (ev.TtsData == null || ev.TtsData.Length <= 0)
            return;

        var speakerData = new List<(MapCoordinates Coordinates, AnnouncementSpeakerComponent Comp)>();
        foreach (var speaker in speakers)
        {
            if (!TryComp<AnnouncementSpeakerComponent>(speaker, out var speakerComp))
                continue;
            if (!speakerComp.Enabled || speakerComp.VolumeModifier <= 0f)
                continue;
            if (speakerComp.RequiresPower)
            {
                if (!TryComp<ApcPowerReceiverComponent>(speaker, out var powerReceiver) || !powerReceiver.Powered)
                    continue;
            }
            speakerData.Add((_xforms.GetMapCoordinates(speaker), speakerComp));
        }

        // Для каждого игрока на станции определяем, какие динамики он слышит
        var playerQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (playerQuery.MoveNext(out var playerUid, out var actor, out var playerXform))
        {
            if (_ignoredRecipients.Contains(actor.PlayerSession))
                continue;

            var playerCoordinates = _xforms.GetMapCoordinates(playerXform);
            var heardSpeakers = speakerData
                .Where(speaker => speaker.Coordinates.MapId == playerCoordinates.MapId)
                .Select(speaker => (
                    speaker.Coordinates,
                    speaker.Comp,
                    DistanceSquared: (speaker.Coordinates.Position - playerCoordinates.Position).LengthSquared()))
                .Where(speaker => speaker.DistanceSquared <= speaker.Comp.Range * speaker.Comp.Range)
                .OrderBy(speaker => speaker.DistanceSquared)
                .Take(MaxAnnouncementTtsSources)
                .Select(speaker => new MultiSpeakerTtsSource(
                    speaker.Coordinates,
                    speaker.Comp.VolumeModifier,
                    speaker.Comp.Range))
                .ToList();

            if (heardSpeakers.Count > 0)
            {
                var evMulti = new PlayMultiSpeakerTTSEvent(heardSpeakers, ev.TtsData, volumeModifier: AnnouncementTtsVolumeModifier);
                RaiseNetworkEvent(evMulti, actor.PlayerSession);
            }
        }
    }

    private async void OnEntitySpoke(EntityUid uid, TTSComponent component, EntitySpokeEvent args)
    {
        var voiceId = component.VoicePrototypeId;
        if (!_isEnabled ||
            args.Message.Length > MaxMessageChars ||
            voiceId == null || string.IsNullOrWhiteSpace(voiceId.Value))
            return;

        var voiceEv = new TransformSpeakerVoiceEvent(uid, voiceId.Value);
        RaiseLocalEvent(uid, voiceEv);
        voiceId = voiceEv.VoiceId;

        if (!GetVoicePrototype(voiceId, out var protoVoice))
        {
            return;
        }

        var accentEvent = new TTSSanitizeEvent(args.Message);
        RaiseLocalEvent(uid, accentEvent);
        var message = accentEvent.Text;

        if (args.ObfuscatedMessage != null)
        {
            HandleWhisper(uid, message, protoVoice);
            return;
        }

        HandleSay(uid, message, protoVoice, voiceEv.Effect);
    }

    private async void HandleSay(EntityUid uid, string message, TTSVoicePrototype voicePrototype, string? effect)
    {
        var recipients = Filter.Pvs(uid, 1F).RemovePlayers(_ignoredRecipients);
        if (!recipients.Recipients.Any())
            return;

        var voiceTasks = new Dictionary<ProtoId<TTSVoicePrototype>, Task<byte[]?>>();
        var overriddenSessions = new List<(ICommonSession Session, ProtoId<TTSVoicePrototype> VoiceId)>();

        foreach (var session in recipients.Recipients.ToArray())
        {
            if (session.AttachedEntity is not { } listener)
                continue;

            if (_schizophrenia.IsHumansMutedForListener(listener, uid))
            {
                recipients.RemovePlayer(session);
                continue;
            }

            if (_schizophrenia.TryGetSameFaceVoice(listener, uid, out var fakeVoice) &&
                GetVoicePrototype(fakeVoice, out var fakeProto))
            {
                recipients.RemovePlayer(session);
                overriddenSessions.Add((session, fakeVoice));
                voiceTasks.TryAdd(fakeVoice, GenerateTTS(message, fakeProto, effect));
            }
        }

        Task<byte[]?>? defaultTask = recipients.Recipients.Any()
            ? GenerateTTS(message, voicePrototype, effect)
            : null;

        var allTasks = new List<Task>(voiceTasks.Values);
        if (defaultTask != null)
            allTasks.Add(defaultTask);

        if (allTasks.Count == 0)
            return;

        await Task.WhenAll(allTasks);

        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            return;

        // За время синтеза игрок мог выключить озвучку.
        recipients.RemovePlayers(_ignoredRecipients);

        var netEntity = GetNetEntity(uid);

        if (defaultTask != null && await defaultTask is { } defaultData)
            RaiseNetworkEvent(new PlayTTSEvent(defaultData, netEntity), recipients);

        foreach (var (session, fakeVoiceId) in overriddenSessions)
        {
            if (!_ignoredRecipients.Contains(session) &&
                voiceTasks.TryGetValue(fakeVoiceId, out var task) &&
                await task is { } fakeData)
            {
                RaiseNetworkEvent(new PlayTTSEvent(fakeData, netEntity), session);
            }
        }
    }

    private async void HandleWhisper(EntityUid uid, string message, TTSVoicePrototype voicePrototype)
    {
        // Шёпот слышен только вблизи, поэтому игроки дальше этого радиуса не повод запрашивать синтез.
        var listeners = Filter.Empty()
            .AddInRange(_xforms.GetMapCoordinates(uid), MathF.Sqrt(WhisperVoiceRangeSquared), _player, EntityManager)
            .RemovePlayers(_ignoredRecipients);

        if (listeners.Count == 0)
            return;

        var voiceTasks = new Dictionary<ProtoId<TTSVoicePrototype>, Task<byte[]?>>();
        var sessionVoices = new List<(ICommonSession Session, ProtoId<TTSVoicePrototype>? FakeVoice)>();
        Task<byte[]?>? defaultTask = null;

        foreach (var session in listeners.Recipients)
        {
            if (session.AttachedEntity is not { } listener || _ignoredRecipients.Contains(session))
                continue;

            if (_schizophrenia.IsHumansMutedForListener(listener, uid))
                continue;

            if (_schizophrenia.TryGetSameFaceVoice(listener, uid, out var fakeVoice) &&
                GetVoicePrototype(fakeVoice, out var fakeProto))
            {
                sessionVoices.Add((session, fakeVoice));
                voiceTasks.TryAdd(fakeVoice, GenerateTTS(message, fakeProto));
            }
            else
            {
                sessionVoices.Add((session, null));
                defaultTask ??= GenerateTTS(message, voicePrototype);
            }
        }

        var allTasks = new List<Task>(voiceTasks.Values);
        if (defaultTask != null)
            allTasks.Add(defaultTask);

        if (allTasks.Count == 0)
            return;

        await Task.WhenAll(allTasks);

        // За время синтеза говорящий мог быть удалён.
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
            !_xformQuery.TryComp(uid, out var sourceXform))
            return;

        var sourcePos = _xforms.GetWorldPosition(sourceXform, _xformQuery);
        var netEntity = GetNetEntity(uid);

        foreach (var (session, fakeVoice) in sessionVoices)
        {
            if (_ignoredRecipients.Contains(session) ||
                session.AttachedEntity is not { } listener ||
                TerminatingOrDeleted(listener) ||
                !_xformQuery.TryComp(listener, out var listenerXform))
            {
                continue;
            }

            // Сохраняем прежний порог слышимости и кривую затухания шёпота.
            var distanceSquared = (sourcePos - _xforms.GetWorldPosition(listenerXform, _xformQuery)).LengthSquared();
            if (distanceSquared > WhisperVoiceRangeSquared)
                continue;

            byte[]? soundData = null;
            if (fakeVoice != null)
            {
                if (voiceTasks.TryGetValue(fakeVoice.Value, out var task))
                    soundData = await task;
            }
            else if (defaultTask != null)
            {
                soundData = await defaultTask;
            }

            if (soundData is null)
                continue;

            var ttsEvent = new PlayTTSEvent(
                soundData,
                netEntity,
                false,
                WhisperVoiceVolumeModifier * (1f - distanceSquared / WhisperVoiceRangeSquared));
            RaiseNetworkEvent(ttsEvent, session);
        }
    }

    private async void HandleRadio(EntityUid[] uids, string message, TTSVoicePrototype voicePrototype, string channelId, string? effect = null, EntityUid? source = null)
    {
        if (!HasRadioListener(uids, channelId))
            return;

        var soundData = await GenerateTTS(message, voicePrototype, _radioEffect);
        if (soundData is null)
            return;

        foreach (var receiver in uids)
        {
            if (_schizophrenia.IsHumansMutedForListener(receiver, source))
                continue;

            if (TryGetRadioListener(receiver, channelId, out var session, out var volume))
                RaiseNetworkEvent(new PlayTTSEvent(soundData, null, true, volume), session);
        }
    }

    private bool HasRadioListener(EntityUid[] uids, string channelId)
    {
        foreach (var receiver in uids)
        {
            if (TryGetRadioListener(receiver, channelId, out _, out _))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Возвращает сессию и громкость канала, если получатель должен услышать озвучку рации.
    /// </summary>
    private bool TryGetRadioListener(
        EntityUid receiver,
        string channelId,
        [NotNullWhen(true)] out ICommonSession? session,
        out float volume)
    {
        session = null;
        volume = 1f;

        if (!TryComp<ActorComponent>(receiver, out var actor) || _ignoredRecipients.Contains(actor.PlayerSession))
            return false;

        if (TryComp<WearingHeadsetComponent>(receiver, out var wearing) && TryComp<HeadsetComponent>(wearing.Headset, out var headset))
            volume = headset.ChannelVolumes.GetValueOrDefault(channelId, 1f);

        session = actor.PlayerSession;
        return volume > 0f;
    }

    // ReSharper disable once InconsistentNaming
    public async Task<byte[]?> GenerateTTS(string text, TTSVoicePrototype voicePrototype, string? effect = null)
    {
        try
        {
            var textSanitized = Sanitize(text);
            if (textSanitized == "") return null;
            if (char.IsLetter(textSanitized[^1]))
                textSanitized += ".";

            return await _ttsManager.ConvertTextToSpeech(voicePrototype, textSanitized, effect);
        }
        catch (Exception e)
        {
            // Catch TTS exceptions to prevent a server crash.
            Logger.Error($"TTS System error: {e.Message}");
        }

        return null;
    }
}

public sealed class TransformSpeakerVoiceEvent : EntityEventArgs
{
    public EntityUid Sender;
    public ProtoId<TTSVoicePrototype> VoiceId;
    public string? Effect;

    public TransformSpeakerVoiceEvent(EntityUid sender, ProtoId<TTSVoicePrototype> voiceId, string? effect = null)
    {
        Sender = sender;
        VoiceId = voiceId;
        Effect = effect;
    }
}

public sealed class TTSSanitizeEvent : EntityEventArgs
{
    public string Text;

    public TTSSanitizeEvent(string text)
    {
        Text = text;
    }
}
