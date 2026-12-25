using Runtime = System.Runtime.CompilerServices;
using Robust.Shared.Timing;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.Messenger;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Radio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Shared.Chat;
using Content.Server.Preferences.Managers;
using Content.Server._Sunrise.PlayerCache;
using Content.Shared.Preferences;
using Content.Server.Administration.Managers;

namespace Content.Server._Sunrise.TTS;

// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    private readonly Runtime.ConditionalWeakTable<ICommonSession, Runtime.StrongBox<TimeSpan>> _sampleCooldowns = new();

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private TTSManager _ttsManager = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private IRobustRandom _rng = default!;
    [Dependency] private IServerPreferencesManager _preferencesManager = default!;
    [Dependency] private PlayerCacheManager _playerCacheManager = default!;
    [Dependency] private ISharedPlayerManager _playerManager = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private SharedEmojiSystem _emojiSystem = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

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


    private const int MaxMessageChars = 100 * 2; // Двойной лимит SingleBubbleCharLimit.
    private bool _isEnabled;
    private string _defaultAnnounceVoice = "Hanson";
    private List<ICommonSession> _ignoredRecipients = new();
    private const float WhisperVoiceVolumeModifier = 0.6f; // Модификатор громкости шёпота.
    private const int WhisperVoiceRange = 3; // Дальность слышимости шёпота в мировых единицах.
    private string _radioEffect = string.Empty;

    public override void Initialize()
    {
        _cfg.OnValueChanged(SunriseCCVars.TTSEnabled, v => _isEnabled = v, true);
        _cfg.OnValueChanged(SunriseCCVars.TTSRadioEffect, OnRadioEffectChanged, true);

        SubscribeLocalEvent<TransformSpeechEvent>(OnTransformSpeech);
        SubscribeLocalEvent<TTSComponent, EntitySpokeEvent>(OnEntitySpoke);
        SubscribeLocalEvent<RadioSpokeEvent>(OnRadioReceiveEvent);
        SubscribeLocalEvent<CollectiveMindSpokeEvent>(OnCollectiveMindSpokeEvent);

        SubscribeNetworkEvent<RequestTtsSampleEvent>(OnRequestTtsSample);
        SubscribeNetworkEvent<ClientOptionTTSEvent>(OnClientOptionTTS);
    }

    private void OnRadioEffectChanged(string value)
    {
        _radioEffect = value;
    }

    private async void OnRequestTtsSample(RequestTtsSampleEvent ev, EntitySessionEventArgs args)
    {
        if (!Enum.IsDefined(ev.Source))
            return;

        var session = args.SenderSession;
        var next = _sampleCooldowns.GetOrCreateValue(session);
        var now = _timing.RealTime;
        if (now < next.Value)
        {
            RaiseNetworkEvent(new TtsSampleEvent(ev.Id, []), session);
            return;
        }

        next.Value = now + TimeSpan.FromSeconds(RequestTtsSampleEvent.CooldownSeconds);
        var voice = ev.Source == TtsSampleSource.Announcement ? _defaultAnnounceVoice : ev.VoiceId;
        byte[]? data = null;
        if (_isEnabled && GetVoicePrototype(voice, out var prototype))
        {
            var effect = ev.Source switch
            {
                TtsSampleSource.Radio => _radioEffect,
                TtsSampleSource.Announcement => _cfg.GetCVar(SunriseCCVars.TTSAnnounceEffect),
                _ => null,
            };
            // При подборе голоса меняем реплики, при сравнении громкости оставляем одну фразу.
            var text = ev.Source == TtsSampleSource.Character ? _rng.Pick(_sampleText) : _sampleText[0];
            data = await GenerateTTS(text, prototype, effect);
        }

        if (session.Status != Robust.Shared.Enums.SessionStatus.Disconnected)
            RaiseNetworkEvent(new TtsSampleEvent(ev.Id, data ?? []), Filter.SinglePlayer(session));
    }

    private async void OnClientOptionTTS(ClientOptionTTSEvent ev, EntitySessionEventArgs args)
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

        var voiceEv = new TransformSpeakerVoiceEvent(args.Source, voiceId.Value, senderComponent.Effect);
        RaiseLocalEvent(args.Source, voiceEv);
        voiceId = voiceEv.VoiceId;

        if (!GetVoicePrototype(voiceId, out var protoVoice))
        {
            return;
        }

        var accentEvent = new TTSSanitizeEvent(args.Message);
        RaiseLocalEvent(args.Source, accentEvent);
        var message = accentEvent.Text;

        HandleRadio(args.Receivers, message, protoVoice, args.ChannelId, voiceEv.Effect);
    }

    private async void OnCollectiveMindSpokeEvent(CollectiveMindSpokeEvent args)
    {
        if (!_isEnabled || args.Message.Length > MaxMessageChars)
            return;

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

        var recipients = Filter.Entities(args.Receivers.ToArray()).RemovePlayers(_ignoredRecipients);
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
    /// Фильтрует получателей станционной озвучки с учётом клиентского отключения TTS.
    /// </summary>
    public Filter FilterAnnouncementRecipients(Filter baseFilter)
    {
        return baseFilter.Clone().RemovePlayers(_ignoredRecipients);
    }

    /// <summary>
    /// Получатели станционной озвучки с учётом клиентского отключения TTS.
    /// </summary>
    public Filter GetAnnouncementRecipients()
    {
        return FilterAnnouncementRecipients(Filter.Broadcast());
    }

    private async void OnEntitySpoke(EntityUid uid, TTSComponent component, EntitySpokeEvent args)
    {
        var voiceId = component.VoicePrototypeId;
        if (!_isEnabled ||
            args.Message.Length > MaxMessageChars ||
            voiceId == null || string.IsNullOrWhiteSpace(voiceId.Value))
            return;

        var voiceEv = new TransformSpeakerVoiceEvent(uid, voiceId.Value, component.Effect);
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
            HandleWhisper(uid, message, protoVoice, voiceEv.Effect);
            return;
        }

        HandleSay(uid, message, protoVoice, voiceEv.Effect);
    }

    private async void HandleSay(EntityUid uid, string message, TTSVoicePrototype voicePrototype, string? effect)
    {

        var recipients = Filter.Pvs(uid, 1F).RemovePlayers(_ignoredRecipients);

        // Если нету получателей TTS, то зачем вообще генерировать его?
        if (!recipients.Recipients.Any())
            return;

        var soundData = await GenerateTTS(message, voicePrototype, effect);

        if (soundData is null || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            return;

        var netEntity = GetNetEntity(uid);

        RaiseNetworkEvent(new PlayTTSEvent(soundData, netEntity), recipients);
    }

    private async void HandleWhisper(EntityUid uid, string message, TTSVoicePrototype voicePrototype, string? effect)
    {
        // Сохраняем эффект голоса, а затухание шёпота применяем отдельно при воспроизведении.
        var soundData = await GenerateTTS(message, voicePrototype, effect);
        if (soundData is null || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
            !_xformQuery.TryComp(uid, out var sourceXform))
            return;

        // TODO: Check obstacles
        var sourcePos = _xforms.GetWorldPosition(sourceXform, _xformQuery);
        var receptions = Filter.Pvs(uid).Recipients;
        foreach (var session in receptions)
        {
            if (!session.AttachedEntity.HasValue)
                continue;

            if (_ignoredRecipients.Contains(session))
                continue;

            if (!_xformQuery.TryComp(session.AttachedEntity.Value, out var xform))
                continue;

            var distance = (sourcePos - _xforms.GetWorldPosition(xform, _xformQuery)).Length();

            if (distance > WhisperVoiceRange)
                continue;

            var ttsEvent = new PlayTTSEvent(
                soundData,
                GetNetEntity(uid),
                false,
                WhisperVoiceVolumeModifier * (1f - distance / WhisperVoiceRange));
            RaiseNetworkEvent(ttsEvent, session);
        }
    }

    private async void HandleRadio(EntityUid[] uids, string message, TTSVoicePrototype voicePrototype, string channelId, string? effect = null)
    {
        var soundData = await GenerateTTS(message, voicePrototype, string.IsNullOrWhiteSpace(effect) ? _radioEffect : effect);
        if (soundData is null)
            return;

        foreach (var receiver in uids)
        {
            if (!TryComp<ActorComponent>(receiver, out var actor))
                continue;

            if (_ignoredRecipients.Contains(actor.PlayerSession))
                continue;

            float volume = 1.0f;
            if (TryComp<WearingHeadsetComponent>(receiver, out var wearing) && TryComp<HeadsetComponent>(wearing.Headset, out var headset))
            {
                volume = headset.ChannelVolumes.GetValueOrDefault(channelId, 1.0f);
            }

            if (volume <= 0f)
                continue;

            RaiseNetworkEvent(new PlayTTSEvent(soundData, null, true, volume), actor.PlayerSession);
        }
    }

    /// <summary>
    /// Глобально воспроизводит TTS-сообщение всем подключённым игрокам, не отключившим TTS.
    /// </summary>
    // ReSharper disable once InconsistentNaming
    public async void PlayGlobalTts(
        string message,
        ProtoId<TTSVoicePrototype>? voiceId = null,
        float volumeModifier = 1.0f,
        string? effect = null)
    {
        if (!_isEnabled || string.IsNullOrWhiteSpace(message))
            return;

        if (!GetVoicePrototype(voiceId, out var protoVoice))
            return;

        var ticker = EntityManager.System<Content.Server.GameTicking.GameTicker>();
        var roundId = ticker.RoundId;
        var roundStart = ticker.RoundStartTimeSpan;
        var runLevel = ticker.RunLevel;
        if (!GetAnnouncementRecipients().Recipients.Any())
            return;

        var soundData = await GenerateTTS(message, protoVoice, effect);
        if (soundData is null || !_isEnabled || ticker.RoundId != roundId
            || ticker.RoundStartTimeSpan != roundStart || ticker.RunLevel != runLevel)
            return;

        // За время синтеза игроки могли переподключиться или отключить озвучку.
        var recipients = GetAnnouncementRecipients();
        if (recipients.Recipients.Any())
            RaiseNetworkEvent(new PlayTTSEvent(soundData, sourceUid: null, isRadio: false, volumeModifier: volumeModifier, isAnnouncement: true), recipients);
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
            // Перехватываем исключения TTS, чтобы ошибка синтеза не роняла сервер.
            Logger.Error($"TTS System error: {e.Message}");
        }

        return null;
    }

    public async Task PlayLobbyTTS(ICommonSession player, string message)
    {
        if (!_isEnabled || !_cfg.GetCVar(SunriseCCVars.TTSLobbyEnabled) || message.Length > MaxMessageChars)
            return;

        var pref = _preferencesManager.GetPreferences(player.UserId);
        if (pref.SelectedCharacter is not HumanoidCharacterProfile humanoidProfile)
            return;

        var voiceId = humanoidProfile.TtsVoice;
        if (!GetVoicePrototype(voiceId, out var protoVoice))
            return;

        var recipients = new List<ICommonSession>();
        foreach (var session in _playerManager.Sessions)
        {
            if (_ignoredRecipients.Contains(session))
                continue;

            if (!_playerCacheManager.GetLobbyOthersTtsEnabled(session.UserId))
                continue;

            recipients.Add(session);
        }

        if (recipients.Count == 0)
            return;

        var soundData = await GenerateTTS(message, protoVoice);
        if (soundData is null)
            return;

        RaiseNetworkEvent(new PlayTTSEvent(soundData, null, false), Filter.Empty().AddPlayers(recipients), recordReplay: false);
    }

    public async Task PlayAdminChatTTS(ICommonSession player, string message)
    {
        if (!_isEnabled || message.Length > MaxMessageChars)
            return;

        var pref = _preferencesManager.GetPreferences(player.UserId);
        if (pref.SelectedCharacter is not HumanoidCharacterProfile humanoidProfile)
            return;

        var voiceId = humanoidProfile.TtsVoice;
        if (!GetVoicePrototype(voiceId, out var protoVoice))
            return;

        var recipients = new List<ICommonSession>();
        foreach (var session in _playerManager.Sessions)
        {
            if (_ignoredRecipients.Contains(session))
                continue;

            if (!_adminManager.IsAdmin(session))
                continue;

            if (!_playerCacheManager.GetAdminChatTtsEnabled(session.UserId))
                continue;

            recipients.Add(session);
        }

        if (recipients.Count == 0)
            return;

        var soundData = await GenerateTTS(message, protoVoice);
        if (soundData is null)
            return;

        RaiseNetworkEvent(new PlayTTSEvent(soundData, null, false), Filter.Empty().AddPlayers(recipients), recordReplay: false);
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
