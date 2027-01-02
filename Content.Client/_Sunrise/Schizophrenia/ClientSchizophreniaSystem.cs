using System.Numerics;
using Content.Client._Sunrise.Chat;
using Content.Client._Sunrise.Schizophrenia.UI;
using Content.Client.Actions.UI;
using Content.Client.Interaction;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Shared.DragDrop;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Polymorph.Components;
using Content.Shared.Rotation;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stealth.Components;
using Robust.Client.Audio;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Schizophrenia;

/// <summary>
/// Клиентская система отображения локальных галлюцинаций, видимых только игроку.
/// </summary>
public sealed partial class ClientSchizophreniaSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAudioManager _audioManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IUserInterfaceManager _uiManager = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private SharedSchizophreniaSystem _sharedSchizo = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IClyde _clyde = default!;


    private static readonly ProtoId<ShaderPrototype> BrainTickleShader = "BrainTickleAcid";
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";
    private static readonly ProtoId<ShaderPrototype> VignetteShader = "GradientCircleMask";

    private SchizophreniaAdminWindow? _adminWindow;
    private readonly HashSet<EntityUid> _hiddenLivingEntities = new();

    #region Состояние визуальных оверлеев и звука

    /// <summary>
    /// Возвращает true, если у игрока сейчас активна галлюцинация с исчезновением людей (трупы или теневой силуэт).
    /// </summary>
    public bool IsLivingHiddenActive => _hideLivingEndTime != TimeSpan.Zero && _timing.CurTime < _hideLivingEndTime;
    private bool _isProcessingHallucinationChat;
    private VignetteState _eyeVignette;
    private SpriteSpecifier? _activeEyeSprite;
    private string? _activeEyeCustomText;
    private int _eyeUiPhraseCount = 6;
    private EntityUid? _eyeDroneStream;
    private TimeSpan _stalkerEndTime;
    private readonly Dictionary<ActionButton, TooltipSupplier?> _savedActionTooltips = new();
    private TimeSpan _sameFaceEndTime;
    private float _sameFaceRadius = 20f;
    private EntityUid? _sameFaceTemplate;
    private EntProtoId? _sameFacePrototype;
    private readonly Dictionary<EntityUid, EntityUid> _sameFaceClones = new();

    private VignetteState _suicideVignette;
    private VignetteState _corpsesVignette;
    private EntityUid? _bloodyCorpsesStream;

    private TimeSpan _stalkerChaseStartTime;
    private SoundSpecifier? _pendingChaseSound;
    private EntityUid? _stalkerAudioStream;
    private ScreenCrashOverlay? _crashOverlay;

    private SpaceHallucinationOverlay? _spaceOverlay;
    private TimeSpan _spaceOverlayEndTime;
    private float? _previousMasterGain;

    private BrainTickleOverlay? _brainTickleOverlay;
    private EntityUid? _brainTickleStream;

    private TeslaApproachOverlay? _teslaOverlay;

    #endregion

    #region Состояние речи и окружения

    private TimeSpan _speechReplaceEndTime;
    private TimeSpan _nextSpeechReplaceAvailableTime;
    private int _speechReplaceListId;
    private string? _speechReplaceCustomText;
    private readonly List<int> _unusedSpeechIndices = new();
    private bool _speechPoolInitialized;

    private TimeSpan _hideLivingEndTime;
    private float _hideLivingRadius = 15f;

    private readonly List<(MapCoordinates Coords, TimeSpan PlayTime, SoundSpecifier Sound)> _pendingWallSteps = new();

    #endregion

    /// <summary>
    /// Возвращает true, если у игрока сейчас активна галлюцинация подмены иконок интерфейса на глаз.
    /// </summary>
    public bool IsEyeUiActive => _activeEyeSprite != null && _timing.CurTime < _eyeVignette.End;

    /// <summary>
    /// Текущий спрайт глаза для подмены иконок интерфейса.
    /// </summary>
    public SpriteSpecifier? ActiveEyeSprite => IsEyeUiActive ? _activeEyeSprite : null;

    /// <summary>
    /// Кастомный текст описания глаза (если задан через админ-меню).
    /// </summary>
    public string? ActiveEyeCustomText => IsEyeUiActive ? _activeEyeCustomText : null;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        if (_suicideVignette.Overlay != null && now >= _suicideVignette.FadeEnd)
            EndVignette(ref _suicideVignette);

        if (_corpsesVignette.Overlay != null && now >= _corpsesVignette.FadeEnd)
            EndVignette(ref _corpsesVignette);

        if (_brainTickleOverlay != null && now >= _brainTickleOverlay.EndTime)
            EndBrainTickleIllusion();

        if (_spaceOverlay != null && now >= _spaceOverlayEndTime)
            EndSpaceIllusion();

        if (_teslaOverlay != null)
            UpdateTeslaIllusion(frameTime);

        if (_hideLivingEndTime != TimeSpan.Zero)
        {
            if (now >= _hideLivingEndTime)
                EndHideLivingIllusion();
            else
                UpdateHideLivingIllusion();
        }

        if (_sameFaceEndTime != TimeSpan.Zero)
        {
            if (now >= _sameFaceEndTime)
                EndSameFaceIllusion();
            else
                UpdateSameFaceIllusion();
        }
        if (_stalkerChaseStartTime != TimeSpan.Zero && now >= _stalkerChaseStartTime)
        {
            _stalkerChaseStartTime = TimeSpan.Zero;
            _stalkerAudioStream = _audio.Stop(_stalkerAudioStream);
            if (_pendingChaseSound != null)
            {
                _stalkerAudioStream = _audio.PlayGlobal(
                    _pendingChaseSound,
                    Filter.Local(),
                    recordReplay: false,
                    AudioParams.Default.WithVolume(2f))?.Entity;
                _pendingChaseSound = null;
            }
        }
        if (_stalkerEndTime != TimeSpan.Zero && now >= _stalkerEndTime)
        {
            _stalkerEndTime = TimeSpan.Zero;
            _stalkerChaseStartTime = TimeSpan.Zero;
            _pendingChaseSound = null;
            _stalkerAudioStream = _audio.Stop(_stalkerAudioStream);
        }

        if (_crashOverlay != null && now >= _crashOverlay.EndTime)
        {
            RemoveOverlay(_crashOverlay);
            _crashOverlay = null;
        }

        UpdatePendingWallSteps(now);
        UpdateEyeUiIllusion(now);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_sameFaceEndTime == TimeSpan.Zero || _sameFaceClones.Count == 0)
            return;

        foreach (var (uid, clone) in _sameFaceClones)
        {
            if (!Exists(uid) || !Exists(clone))
                continue;

            var targetMap = _transform.GetMapCoordinates(uid);
            if (_transform.GetMapCoordinates(clone).MapId != targetMap.MapId)
                _transform.SetMapCoordinates(clone, targetMap);
            else
            {
                var (worldPos, worldRot) = _transform.GetWorldPositionRotation(uid);
                _transform.SetWorldPositionRotation(clone, worldPos, worldRot);
            }
        }
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ClearAllClientEffects();
    }
    #region Обработчики событий

    [SubscribeNetworkEvent]
    private void OnHallucination(SchizophreniaHallucinationEvent ev)
    {
        var player = GetEntity(ev.Target);
        if (!Exists(player))
            return;

        var comp = CompOrNull<SchizophreniaComponent>(player) ?? new SchizophreniaComponent();
        var cfg = _proto.Index(comp.Config);

        switch (ev.Type)
        {
            case HallucinationType.SpaceTeleport:
                TriggerSpaceIllusion(player, ev.Duration);
                break;

            case HallucinationType.VoiceInHead:
                TriggerVoiceInHead(player, comp, ev.CustomText);
                break;

            case HallucinationType.FakeSpeech:
                TriggerFakeSpeech(player, comp, ev.CustomText);
                break;

            case HallucinationType.EyeInterface:
                var duration = ev.Duration > 0f
                    ? ev.Duration
                    : _random.NextFloat(cfg.MinEyeUiDuration, cfg.MaxEyeUiDuration);
                TriggerEyeUiIllusion(comp, duration, ev.CustomText);
                break;

            case HallucinationType.TeslaApproach:
                TriggerTeslaIllusion(player, comp);
                break;

            case HallucinationType.PhantomAirlockSteps:
                TriggerPhantomAirlockSteps(player, comp);
                break;

            case HallucinationType.SpeechReplace:
                TriggerSpeechReplace(comp, ev.Duration > 0f ? ev.Duration : cfg.SpeechReplaceDuration, ev.CustomText);
                break;

            case HallucinationType.BrainTickle:
                var variant = ev.Variant is >= 1 and <= 4 ? ev.Variant : _random.Next(1, 5);
                var (sound, defaultDur) = variant switch
                {
                    1 => (cfg.BrainTickle1Sound, cfg.BrainTickle1Duration),
                    2 => (cfg.BrainTickle2Sound, cfg.BrainTickle2Duration),
                    3 => (cfg.BrainTickle3Sound, cfg.BrainTickle3Duration),
                    _ => (cfg.BrainTickle4Sound, cfg.BrainTickle4Duration),
                };
                TriggerBrainTickle(sound, ev.Duration > 0f ? ev.Duration : defaultDur, variant - 1);
                break;

            case HallucinationType.BloodyCorpses:
                var corpseDur = ev.Duration > 0f
                    ? ev.Duration
                    : _random.NextFloat(cfg.MinCorpsesDuration, cfg.MaxCorpsesDuration);
                TriggerHideLivingIllusion(comp, corpseDur);
                break;

            case HallucinationType.FakeSuicide:
                var shockDur = ev.Duration > 0f ? ev.Duration : cfg.FakeSuicideVignetteDuration;
                EndVignette(ref _suicideVignette);
                StartVignette(ref _suicideVignette, cfg.FakeSuicideVignetteInDuration, shockDur, staticEdges: false);
                break;

            case HallucinationType.SameFace:
                var sameFaceDur = ev.Duration > 0f
                    ? ev.Duration
                    : _random.NextFloat(cfg.MinSameFaceDuration, cfg.MaxSameFaceDuration);
                var template = ev.TemplateEntity != null ? GetEntity(ev.TemplateEntity.Value) : EntityUid.Invalid;
                TriggerSameFaceIllusion(comp, sameFaceDur, template, ev.TemplatePrototype);
                break;

            case HallucinationType.ShadowStalker:
                TriggerShadowStalkerIllusion(comp, ev.Duration);
                break;

            case HallucinationType.ShadowStalkerCaught:
                TriggerShadowStalkerCrash(comp, ev.Duration > 0f ? ev.Duration : cfg.ShadowStalkerCrashDuration);
                break;
        }
    }

    [SubscribeNetworkEvent]
    private void OnOpenAdminUi(SchizophreniaOpenAdminUiEvent ev)
    {
        _adminWindow?.Close();
        _adminWindow = new SchizophreniaAdminWindow();
        _adminWindow.OnActionPressed += (action, type, customText) =>
        {
            RaiseNetworkEvent(new SchizophreniaAdminActionEvent(ev.Target, action, type, customText));
        };
        _adminWindow.OpenCentered();
    }

    private void StartVignette(ref VignetteState state, float inDuration, float fadeOutDuration, bool staticEdges)
    {
        var now = _timing.CurTime;
        state.Start = now;
        state.End = now + TimeSpan.FromSeconds(inDuration);
        state.FadeEnd = state.End + TimeSpan.FromSeconds(fadeOutDuration);

        if (state.Overlay == null)
        {
            var box = new VignetteTimeBox();
            state.TimeBox = box;
            state.Overlay = new SchizophreniaVignetteOverlay(_timing, _proto, box, staticEdges);
            _overlayManager.AddOverlay(state.Overlay);
        }

        if (state.TimeBox != null)
        {
            state.TimeBox.Start = state.Start;
            state.TimeBox.End = state.End;
            state.TimeBox.FadeEnd = state.FadeEnd;
        }
    }

    private void EndVignette(ref VignetteState state)
    {
        RemoveOverlay(state.Overlay);
        state.Overlay = null;
        state.TimeBox = null;
        state.Start = TimeSpan.Zero;
        state.End = TimeSpan.Zero;
        state.FadeEnd = TimeSpan.Zero;
    }
    /// <summary>
    /// Проверяет, следует ли заглушить воспроизведение TTS от указанного источника из-за активных галлюцинаций.
    /// </summary>
    public bool ShouldSuppressTts(EntityUid? source, bool isRadio)
    {
        if (source == null)
            return false;

        var localPlayer = _playerManager.LocalEntity;
        if (localPlayer == null || !Exists(localPlayer.Value))
            return false;

        if (TryComp<SchizophreniaComponent>(localPlayer.Value, out var comp) &&
            _status.HasStatusEffect(localPlayer.Value, _proto.Index(comp.Config).SuppressionStatusEffect))
        {
            return false;
        }

        if (!Exists(source.Value) || source.Value == localPlayer.Value || !HasComp<MobStateComponent>(source.Value))
            return false;

        if (IsLivingHiddenActive)
            return true;

        if (!isRadio && _timing.CurTime < _speechReplaceEndTime)
            return true;

        return false;
    }
    [SubscribeLocalEvent]
    private void OnChatModify(SunriseChatModifyEvent ev)
    {
        if (_isProcessingHallucinationChat)
            return;

        var localPlayer = _playerManager.LocalEntity;
        if (localPlayer == null || !Exists(localPlayer.Value))
            return;

        // 1. Во время исчезновения людей блокируем ВСЕ каналы от других персонажей (включая рацию и коллективный разум)
        if (IsLivingHiddenActive)
        {
            var msgSender = GetEntity(ev.Message.SenderEntity);
            if (msgSender != localPlayer.Value &&
                (ev.Message.Channel == ChatChannel.Local ||
                 ev.Message.Channel == ChatChannel.Whisper ||
                 ev.Message.Channel == ChatChannel.Radio ||
                 ev.Message.Channel == ChatChannel.CollectiveMind))
            {
                ev.Cancelled = true;
                return;
            }
        }

        // 2. Дальше идёт логика подмены речи — она работает только для локального чата и шёпота
        if (ev.Message.Channel != ChatChannel.Local && ev.Message.Channel != ChatChannel.Whisper)
            return;

        var sender = GetEntity(ev.Message.SenderEntity);
        if (!Exists(sender) || sender == localPlayer.Value || !HasComp<MobStateComponent>(sender))
            return;

        var now = _timing.CurTime;
        var hasSchizo = TryComp<SchizophreniaComponent>(localPlayer.Value, out var existingComp);
        var comp = existingComp ?? new SchizophreniaComponent();
        var cfg = _proto.Index(comp.Config);

        if (hasSchizo && _status.HasStatusEffect(localPlayer.Value, cfg.SuppressionStatusEffect))
        {
            _speechReplaceEndTime = TimeSpan.Zero;
            return;
        }

        if (now >= _speechReplaceEndTime)
        {
            if (!hasSchizo ||
                comp.SeverityStage <= 0 ||
                _nextSpeechReplaceAvailableTime > now ||
                HasActiveClientHallucination())
            {
                return;
            }

            if (!_random.Prob(cfg.SpeechReplaceChance))
                return;

            TriggerSpeechReplace(comp, cfg.SpeechReplaceDuration);
        }

        var playerName = MetaData(localPlayer.Value).EntityName;
        var speakerName = Identity.Name(sender, EntityManager);
        var replacedText = !string.IsNullOrWhiteSpace(_speechReplaceCustomText)
            ? _speechReplaceCustomText
            : Loc.GetString($"schizophrenia-replace-{_speechReplaceListId}-{_random.Next(1, cfg.SpeechReplacePhrasesPerList + 1)}", ("name", playerName));

        var isWhisper = ev.Message.Channel == ChatChannel.Whisper;
        ev.Message.Message = replacedText;
        ev.Message.WrappedMessage = FormatWrappedChat(
            speakerName,
            replacedText,
            isWhisper ? "chat-speech-verb-whisper" : "chat-speech-verb-default",
            isWhisper ? 10 : 12);
    }

    [SubscribeNetworkEvent]
    private void OnClearEffects(SchizophreniaClearEffectsEvent ev)
    {
        ClearAllClientEffects();
    }

    private void ClearAllClientEffects()
    {
        EndVignette(ref _suicideVignette);
        EndVignette(ref _corpsesVignette);
        EndSpaceIllusion();
        EndEyeUiIllusion();
        EndTeslaIllusion();
        EndBrainTickleIllusion();
        EndHideLivingIllusion();
        EndSameFaceIllusion();
        _stalkerChaseStartTime = TimeSpan.Zero;
        _pendingChaseSound = null;
        _stalkerAudioStream = _audio.Stop(_stalkerAudioStream);
        RemoveOverlay(_crashOverlay);
        _crashOverlay = null;

        _speechReplaceEndTime = TimeSpan.Zero;
        _speechReplaceCustomText = null;
        _pendingWallSteps.Clear();
    }

    private bool HasActiveClientHallucination()
    {
        return _spaceOverlay != null ||
               _eyeVignette.Overlay != null ||
               _brainTickleOverlay != null ||
               _teslaOverlay != null ||
               _corpsesVignette.Overlay != null ||
               _suicideVignette.Overlay != null ||
               _hideLivingEndTime != TimeSpan.Zero ||
               _sameFaceEndTime != TimeSpan.Zero ||
               _crashOverlay != null;
    }

    private void RemoveOverlay(Overlay? overlay)
    {
        if (overlay != null)
            _overlayManager.RemoveOverlay(overlay);
    }

    private string FormatWrappedChat(string speakerName, string message, string verbKey = "chat-speech-verb-default", int fontSize = 12)
    {
        return Loc.GetString(
            "chat-manager-entity-say-wrap-message",
            ("entityName", speakerName),
            ("verb", Loc.GetString(verbKey)),
            ("fontType", "Default"),
            ("fontSize", fontSize),
            ("message", FormattedMessage.EscapeText(message)));
    }

    private void TriggerFakeSpeech(EntityUid player, SchizophreniaComponent comp, string? customText = null)
    {
        var cfg = _proto.Index(comp.Config);
        var hasCustom = !string.IsNullOrWhiteSpace(customText);

        if (!hasCustom)
        {
            if (!_speechPoolInitialized)
            {
                _speechPoolInitialized = true;
                for (var i = 1; i <= cfg.SpeechPhraseCount; i++)
                    _unusedSpeechIndices.Add(i);
            }

            if (_unusedSpeechIndices.Count == 0)
            {
                TriggerVoiceInHead(player, comp);
                return;
            }
        }

        if (!_sharedSchizo.TryPickNearbyMob(player, cfg.FakeSpeechRadius, requireHumanoid: false, out var speaker))
        {
            TriggerVoiceInHead(player, comp, customText);
            return;
        }

        string fakeSpeech;
        if (hasCustom)
        {
            fakeSpeech = customText!;
        }
        else
        {
            var listIdx = _random.Next(_unusedSpeechIndices.Count);
            var phraseId = _unusedSpeechIndices[listIdx];
            _unusedSpeechIndices.RemoveAt(listIdx);
            fakeSpeech = Loc.GetString($"schizophrenia-heard-{phraseId}", ("name", MetaData(player).EntityName));
        }

        var wrapped = FormatWrappedChat(MetaData(speaker).EntityName, fakeSpeech);
        var chatController = _uiManager.GetUIController<ChatUIController>();
        _isProcessingHallucinationChat = true;

        // Try-finally: гарантированный сброс флага защиты от рекурсии при обработке сообщения чата
        try
        {
            chatController.ProcessChatMessage(new ChatMessage(ChatChannel.Local, fakeSpeech, wrapped, GetNetEntity(speaker), null));
        }
        finally
        {
            _isProcessingHallucinationChat = false;
        }
    }

    private void TriggerVoiceInHead(EntityUid player, SchizophreniaComponent comp, string? customText = null)
    {
        var cfg = _proto.Index(comp.Config);
        string text;
        if (!string.IsNullOrWhiteSpace(customText))
        {
            text = customText;
        }
        else if (_random.Prob(cfg.VoiceKillTargetChance) &&
                _sharedSchizo.TryPickNearbyMob(player, cfg.FakeSpeechRadius, requireHumanoid: true, out var target))
        {
            var phraseId = _random.Next(1, cfg.VoiceKillPhraseCount + 1);
            text = Loc.GetString(
                $"schizophrenia-voice-kill-{phraseId}",
                ("player", MetaData(player).EntityName),
                ("target", MetaData(target).EntityName));
        }
        else
        {
            text = Loc.GetString($"schizophrenia-voice-{_random.Next(1, 6)}");
        }

        var chatController = _uiManager.GetUIController<ChatUIController>();
        _isProcessingHallucinationChat = true;

        // Try-finally: гарантированный сброс флага защиты от рекурсии при отправке галлюцинаторного эмоута
        try
        {
            chatController.ProcessChatMessage(new ChatMessage(ChatChannel.Emotes, text, text, NetEntity.Invalid, null));
        }
        finally
        {
            _isProcessingHallucinationChat = false;
        }

        if (cfg.WhisperSound != null)
            _audio.PlayGlobal(cfg.WhisperSound, Filter.Local(), false);
    }

    private void TriggerSpeechReplace(SchizophreniaComponent comp, float duration, string? customText = null)
    {
        var cfg = _proto.Index(comp.Config);
        _speechReplaceEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        _nextSpeechReplaceAvailableTime = _timing.CurTime + TimeSpan.FromSeconds(cfg.SpeechReplaceCooldown);
        _speechReplaceListId = _random.Next(1, cfg.SpeechReplaceListCount + 1);
        _speechReplaceCustomText = customText;
    }

    private void TriggerSpaceIllusion(EntityUid player, float duration)
    {
        _spaceOverlayEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);

        if (_spaceOverlay == null)
        {
            _spaceOverlay = new SpaceHallucinationOverlay(player);
            _overlayManager.AddOverlay(_spaceOverlay);
        }

        if (_previousMasterGain == null)
        {
            _previousMasterGain = _audioManager.BaseGain;
            _audioManager.SetMasterGain(_previousMasterGain.Value * 0.05f);
        }
    }

    private void EndSpaceIllusion()
    {
        RemoveOverlay(_spaceOverlay);
        _spaceOverlay = null;

        if (_previousMasterGain != null)
        {
            _audioManager.SetMasterGain(_cfg.GetCVar(CVars.AudioMasterVolume));
            _previousMasterGain = null;
        }
    }
    private void TriggerEyeUiIllusion(SchizophreniaComponent comp, float duration, string? customText = null)
    {
        var cfg = _proto.Index(comp.Config);
        ClearHudEyeOnly();
        _activeEyeSprite = cfg.EyeUiSprite;
        _activeEyeCustomText = customText;
        _eyeUiPhraseCount = cfg.EyeUiPhraseCount;

        _eyeDroneStream = _audio.Stop(_eyeDroneStream);
        _eyeDroneStream = _audio.PlayGlobal(
            cfg.EyeUiDroneSound,
            Filter.Local(),
            recordReplay: false,
            AudioParams.Default.WithLoop(true).WithVolume(-24f))?.Entity;

        StartVignette(ref _eyeVignette, duration, cfg.EyeUiFadeOutDuration, staticEdges: false);
        _savedActionTooltips.Clear();
        SetHudEyeState(true);
    }


    private void UpdateEyeUiIllusion(TimeSpan now)
    {
        if (_eyeVignette.Overlay == null)
            return;

        if (now < _eyeVignette.End)
        {
            SetHudEyeState(true);
            if (_eyeDroneStream != null)
            {
                var total = (_eyeVignette.End - _eyeVignette.Start).TotalSeconds;
                var progress = total > 0 ? Math.Clamp((float)((now - _eyeVignette.Start).TotalSeconds / total), 0f, 1f) : 1f;
                var eased = progress * progress * (3f - 2f * progress);
                _audio.SetVolume(_eyeDroneStream, MathHelper.Lerp(-24f, 2f, eased));
            }
        }
        else if (now < _eyeVignette.FadeEnd)
        {
            ClearHudEyeOnly();
            if (_eyeDroneStream != null)
            {
                var fadeTotal = (_eyeVignette.FadeEnd - _eyeVignette.End).TotalSeconds;
                var fadeProgress = fadeTotal > 0 ? Math.Clamp((float)((now - _eyeVignette.End).TotalSeconds / fadeTotal), 0f, 1f) : 1f;
                _audio.SetVolume(_eyeDroneStream, MathHelper.Lerp(2f, -45f, fadeProgress));
            }
        }
        else
        {
            EndEyeUiIllusion();
        }
    }

    private void ClearHudEyeOnly()
    {
        if (_activeEyeSprite == null)
            return;

        _activeEyeSprite = null;
        _activeEyeCustomText = null;
        SetHudEyeState(false);
        _savedActionTooltips.Clear();
    }

    private void EndEyeUiIllusion()
    {
        ClearHudEyeOnly();
        _eyeDroneStream = _audio.Stop(_eyeDroneStream);
        EndVignette(ref _eyeVignette);
    }

    private (string Title, string Desc) GetRandomEyeText()
    {
        var idx = _random.Next(1, _eyeUiPhraseCount + 1);
        var title = Loc.GetString($"schizophrenia-eye-ui-name-{idx}");
        var desc = !string.IsNullOrWhiteSpace(_activeEyeCustomText)
            ? _activeEyeCustomText
            : Loc.GetString($"schizophrenia-eye-ui-desc-{idx}");
        return (title, desc);
    }

    private void SetHudEyeState(bool active)
    {
        if (_uiManager.ActiveScreen != null)
            ApplyEyeRecursive(_uiManager.ActiveScreen, active);
    }

    private void ApplyEyeRecursive(Control control, bool active)
    {
        if (control is AlertControl alert)
        {
            if (active && _activeEyeSprite != null)
            {
                if (!alert.HasSunriseOverride)
                {
                    var (title, desc) = GetRandomEyeText();
                    alert.SetSunriseAlertOverride(_activeEyeSprite, title, desc);
                }
            }
            else if (alert.HasSunriseOverride)
            {
                alert.SetSunriseAlertOverride(null);
            }
        }
        else if (control is ActionButton button)
        {
            const string eyeOverlayName = "SunriseEyeOverlay";
            TextureRect? existingOverlay = null;
            foreach (var child in button.Children)
            {
                if (child is TextureRect rect && rect.Name == eyeOverlayName)
                {
                    existingOverlay = rect;
                    break;
                }
            }

            if (active && _activeEyeSprite != null)
            {
                if (button.Action == null && !_savedActionTooltips.ContainsKey(button))
                    return;

                if (_savedActionTooltips.TryAdd(button, button.TooltipSupplier))
                {
                    var (title, desc) = GetRandomEyeText();
                    button.TooltipSupplier = _ => new ActionAlertTooltip(
                        FormattedMessage.FromMarkupPermissive(title),
                        FormattedMessage.FromMarkupPermissive(desc));
                    button.HideTooltip();
                }

                HideSpriteViewsRecursive(button);

                if (existingOverlay == null)
                {
                    button.AddChild(new TextureRect
                    {
                        Name = eyeOverlayName,
                        Texture = _sprite.Frame0(_activeEyeSprite),
                        TextureScale = new Vector2(2, 2),
                        Stretch = TextureRect.StretchMode.KeepCentered,
                        HorizontalExpand = true,
                        VerticalExpand = true,
                    });
                }
            }
            else if (_savedActionTooltips.Remove(button, out var originalSupplier))
            {
                existingOverlay?.Orphan();
                button.TooltipSupplier = originalSupplier;
                button.HideTooltip();
                button.UpdateIcons();
            }
        }

        foreach (var child in control.Children)
            ApplyEyeRecursive(child, active);
    }

    [SubscribeLocalEvent(after: [typeof(DragDropSystem)])]
    private void OnHallucinationCanDrag(Entity<HallucinationEntityComponent> ent, ref CanDragEvent args)
    {
        args.Handled = false;
    }

    [SubscribeLocalEvent]
    private void OnHallucinationClientStartup(Entity<HallucinationEntityComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.IsShadowStalker && TryComp<SpriteComponent>(ent.Owner, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), Color.Black);
    }

    private static void HideSpriteViewsRecursive(Control control)
    {
        if (control is SpriteView spriteView)
            spriteView.Visible = false;

        foreach (var child in control.Children)
            HideSpriteViewsRecursive(child);
    }
    private void TriggerPhantomAirlockSteps(EntityUid player, SchizophreniaComponent comp)
    {
        var cfg = _proto.Index(comp.Config);
        var playerCoords = _transform.GetMapCoordinates(player);
        var hasOccludedSource = _sharedSchizo.TryFindOccludedWallSource(player, out var startCoords);

        if (!hasOccludedSource)
        {
            var angle = _random.NextAngle();
            var dist = _random.NextFloat(5f, 8f);
            startCoords = new MapCoordinates(playerCoords.Position + angle.ToVec() * dist, playerCoords.MapId);
        }

        _pendingWallSteps.Clear();

        if (hasOccludedSource)
        {
            var airlockResolved = _audio.ResolveSound(cfg.PhantomAirlockSound);
            if (airlockResolved != default)
            {
                _audio.PlayStatic(
                    airlockResolved,
                    Filter.Local(),
                    _transform.ToCoordinates(startCoords),
                    false,
                    AudioParams.Default.WithVolume(-2f));
            }
        }

        var dirToPlayer = playerCoords.Position - startCoords.Position;
        var distToPlayer = dirToPlayer.Length();
        var stepDir = distToPlayer > 0.01f ? dirToPlayer / distToPlayer : Vector2.Zero;

        for (var i = 1; i <= cfg.PhantomStepCount; i++)
        {
            var progress = Math.Min(i * 0.55f, Math.Max(0f, distToPlayer - 2.5f));
            var stepPos = startCoords.Position + stepDir * progress;
            var playTime = _timing.CurTime + TimeSpan.FromSeconds(0.45f + i * cfg.PhantomStepInterval);

            _pendingWallSteps.Add((new MapCoordinates(stepPos, startCoords.MapId), playTime, cfg.PhantomFootstepSound));
        }
    }


    private void UpdatePendingWallSteps(TimeSpan now)
    {
        for (var i = _pendingWallSteps.Count - 1; i >= 0; i--)
        {
            var (coords, playTime, sound) = _pendingWallSteps[i];
            if (playTime > now)
                continue;

            _pendingWallSteps.RemoveAt(i);

            var dist = 5f;
            if (_playerManager.LocalEntity is { } localEnt && Exists(localEnt))
            {
                var playerPos = _transform.GetMapCoordinates(localEnt).Position;
                dist = (coords.Position - playerPos).Length();
            }

            var wallVolume = MathHelper.Lerp(6f, -2f, Math.Clamp(dist / 12f, 0f, 1f));
            _audio.PlayGlobal(
                sound,
                Filter.Local(),
                recordReplay: false,
                AudioParams.Default.WithVolume(wallVolume).WithPitchScale(0.92f));
        }
    }
    private void TriggerSameFaceIllusion(
        SchizophreniaComponent comp,
        float duration,
        EntityUid template,
        EntProtoId? templatePrototype = null)
    {
        EndSameFaceIllusion();
        if (templatePrototype == null && !Exists(template))
            return;

        var cfg = _proto.Index(comp.Config);
        if (cfg.SameFaceSound != null)
            _audio.PlayGlobal(cfg.SameFaceSound, Filter.Local(), recordReplay: false, AudioParams.Default.WithVolume(2f));

        _sameFaceTemplate = templatePrototype == null ? template : null;
        _sameFacePrototype = templatePrototype;
        _sameFaceRadius = cfg.SameFaceRadius;
        _sameFaceEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        UpdateSameFaceIllusion();
    }


    private void UpdateSameFaceIllusion()
    {
        var localPlayer = _playerManager.LocalEntity;
        var hasValidTemplate = _sameFacePrototype != null || (_sameFaceTemplate is { } tpl && Exists(tpl));
        if (localPlayer == null || !Exists(localPlayer.Value) || !hasValidTemplate)
        {
            EndSameFaceIllusion();
            return;
        }

        var origin = _transform.GetMapCoordinates(localPlayer.Value);
        var activeTargets = new HashSet<EntityUid>();

        foreach (var mob in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(origin, _sameFaceRadius))
        {
            var uid = mob.Owner;
            if (uid == localPlayer.Value || HasComp<HallucinationEntityComponent>(uid) || HasComp<StealthComponent>(uid))
                continue;

            if (TryComp<MobStateComponent>(uid, out var mobState) && mobState.CurrentState == MobState.Dead)
                continue;

            var isAlreadyTracked = _sameFaceClones.TryGetValue(uid, out var clone) && Exists(clone);
            if (!isAlreadyTracked)
            {
                if (HasComp<ChameleonDisguisedComponent>(uid) ||
                    !TryComp<SpriteComponent>(uid, out var initialSprite) ||
                    !initialSprite.Visible)
                {
                    continue;
                }

                _sprite.SetVisible((uid, initialSprite), false);
                clone = SpawnClientSameFaceClone(_transform.GetMapCoordinates(uid));
                _sameFaceClones[uid] = clone;
            }
            else if (TryComp<SpriteComponent>(uid, out var sprite) && sprite.Visible)
            {
                _sprite.SetVisible((uid, sprite), false);
            }

            activeTargets.Add(uid);

            if (_appearance.TryGetData<RotationState>(uid, RotationVisuals.RotationState, out var rotState))
                _appearance.SetData(clone, RotationVisuals.RotationState, rotState);
        }

        foreach (var (uid, clone) in _sameFaceClones.ToArray())
        {
            if (activeTargets.Contains(uid))
                continue;

            if (Exists(clone))
                QueueDel(clone);

            if (Exists(uid) && TryComp<SpriteComponent>(uid, out var sprite) && !HasComp<ChameleonDisguisedComponent>(uid))
                _sprite.SetVisible((uid, sprite), true);

            _sameFaceClones.Remove(uid);
        }
    }

    private EntityUid SpawnClientSameFaceClone(MapCoordinates coords)
    {
        EntityUid clone;
        if (_sameFacePrototype is { } monsterProto)
        {
            clone = Spawn(monsterProto, coords);
        }
        else
        {
            var template = _sameFaceTemplate!.Value;
            var protoId = MetaData(template).EntityPrototype?.ID ?? "MobHuman";
            clone = Spawn(protoId, coords);

            if (TryComp<HumanoidProfileComponent>(template, out var srcProfile) &&
                TryComp<HumanoidProfileComponent>(clone, out var dstProfile))
            {
                _serialization.CopyTo(srcProfile, ref dstProfile, notNullableOverride: true);
            }

            _visualBody.CopyAppearanceFrom(template, clone);
            _metaData.SetEntityName(clone, MetaData(template).EntityName);
            _identity.QueueIdentityUpdate(clone);

            if (_inventory.TryGetSlots(template, out var slots))
            {
                foreach (var slot in slots)
                {
                    if (!_inventory.TryGetSlotEntity(template, slot.Name, out var item) || !Exists(item.Value))
                        continue;

                    var itemProto = MetaData(item.Value).EntityPrototype?.ID;
                    if (itemProto == null)
                        continue;

                    var fakeItem = Spawn(itemProto, coords);
                    if (!_inventory.TryEquip(clone, fakeItem, slot.Name, silent: true, force: true))
                        QueueDel(fakeItem);
                }
            }
        }

        var hallu = EnsureComp<HallucinationEntityComponent>(clone);
        hallu.DespawnOnHit = false;
        hallu.DespawnOnInteract = false;

        _physics.SetCanCollide(clone, false);
        if (TryComp<FixturesComponent>(clone, out var fixtures))
        {
            foreach (var fixture in fixtures.Fixtures.Values)
                _physics.SetHard(clone, fixture, false, fixtures);
        }

        return clone;
    }

    private void EndSameFaceIllusion()
    {
        foreach (var (uid, clone) in _sameFaceClones)
        {
            if (Exists(clone))
                QueueDel(clone);

            if (Exists(uid) && TryComp<SpriteComponent>(uid, out var sprite) && !HasComp<ChameleonDisguisedComponent>(uid))
                _sprite.SetVisible((uid, sprite), true);
        }

        _sameFaceClones.Clear();
        _sameFaceTemplate = null;
        _sameFacePrototype = null;
        _sameFaceEndTime = TimeSpan.Zero;
    }

    private void TriggerBrainTickle(SoundSpecifier sound, float duration, int mode)
    {
        EndBrainTickleIllusion();

        var now = _timing.CurTime;
        _brainTickleStream = _audio.PlayGlobal(
            sound,
            Filter.Local(),
            recordReplay: false,
            AudioParams.Default.WithVolume(2f))?.Entity;

        _brainTickleOverlay = new BrainTickleOverlay(
            _timing,
            _proto,
            now,
            now + TimeSpan.FromSeconds(duration),
            mode);

        _overlayManager.AddOverlay(_brainTickleOverlay);
    }

    private void EndBrainTickleIllusion()
    {
        _brainTickleStream = _audio.Stop(_brainTickleStream);
        RemoveOverlay(_brainTickleOverlay);
        _brainTickleOverlay = null;
    }

    private void TriggerHideLivingIllusion(SchizophreniaComponent comp, float duration)
    {
        var cfg = _proto.Index(comp.Config);
        EndHideLivingIllusion();
        EndVignette(ref _corpsesVignette);

        if (cfg.BloodyCorpsesSound != null)
        {
            _bloodyCorpsesStream = _audio.PlayGlobal(
                cfg.BloodyCorpsesSound,
                Filter.Local(),
                recordReplay: false,
                AudioParams.Default.WithVolume(2f))?.Entity;
        }

        StartVignette(ref _corpsesVignette, duration, cfg.CorpsesFadeOutDuration, staticEdges: true);
        _hideLivingRadius = cfg.HideLivingRadius;
        _hideLivingEndTime = _corpsesVignette.End;
        UpdateHideLivingIllusion();
    }

    private void TriggerShadowStalkerIllusion(SchizophreniaComponent comp, float totalDuration)
    {
        var cfg = _proto.Index(comp.Config);
        EndHideLivingIllusion();
        EndVignette(ref _corpsesVignette);
        _stalkerAudioStream = _audio.Stop(_stalkerAudioStream);

        var introTotal = cfg.ShadowStalkerInitialDuration + cfg.ShadowStalkerSilenceDelay;
        var duration = totalDuration > 0f ? totalDuration : introTotal + cfg.ShadowStalkerChaseDuration;

        if (cfg.ShadowStalkerInitialSound != null)
        {
            _stalkerAudioStream = _audio.PlayGlobal(
                cfg.ShadowStalkerInitialSound,
                Filter.Local(),
                recordReplay: false,
                AudioParams.Default.WithVolume(2f))?.Entity;
        }

        _pendingChaseSound = cfg.ShadowStalkerChaseSound;
        _stalkerChaseStartTime = _timing.CurTime + TimeSpan.FromSeconds(introTotal);

        // Затемнение и виньетка по углам на всё время вступления и погони
        StartVignette(ref _corpsesVignette, duration, cfg.ShadowStalkerFadeOutDuration, staticEdges: true);
        _hideLivingRadius = cfg.ShadowStalkerHideRadius;
        _hideLivingEndTime = _corpsesVignette.End;
        UpdateHideLivingIllusion();
    }

    private void TriggerShadowStalkerCrash(SchizophreniaComponent comp, float crashDuration)
    {
        var cfg = _proto.Index(comp.Config);
        EndHideLivingIllusion();
        EndVignette(ref _corpsesVignette);
        _stalkerChaseStartTime = TimeSpan.Zero;
        _pendingChaseSound = null;
        _stalkerAudioStream = _audio.Stop(_stalkerAudioStream);

        if (cfg.ShadowStalkerCrashSound != null)
        {
            _audio.PlayGlobal(
                cfg.ShadowStalkerCrashSound,
                Filter.Local(),
                recordReplay: false,
                AudioParams.Default.WithVolume(2.5f));
        }

        RemoveOverlay(_crashOverlay);
        _crashOverlay = new ScreenCrashOverlay(
            _timing,
            _proto,
            _clyde,
            _timing.CurTime + TimeSpan.FromSeconds(crashDuration));
        _overlayManager.AddOverlay(_crashOverlay);
    }
    private void UpdateHideLivingIllusion()
    {
        var localPlayer = _playerManager.LocalEntity;
        if (localPlayer == null || !Exists(localPlayer.Value))
            return;

        var origin = _transform.GetMapCoordinates(localPlayer.Value);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(origin, _hideLivingRadius))
        {
            var uid = mob.Owner;
            if (uid == localPlayer.Value || HasComp<HallucinationEntityComponent>(uid) || HasComp<StealthComponent>(uid))
                continue;

            if (mob.Comp.CurrentState == MobState.Dead || !TryComp<SpriteComponent>(uid, out var sprite) || !sprite.Visible)
                continue;

            _hiddenLivingEntities.Add(uid);
            _sprite.SetVisible((uid, sprite), false);
        }
    }

    private void EndHideLivingIllusion()
    {
        _bloodyCorpsesStream = _audio.Stop(_bloodyCorpsesStream);

        foreach (var uid in _hiddenLivingEntities)
        {
            if (Exists(uid) && TryComp<SpriteComponent>(uid, out var sprite) && !HasComp<ChameleonDisguisedComponent>(uid))
                _sprite.SetVisible((uid, sprite), true);
        }

        _hiddenLivingEntities.Clear();
        _hideLivingEndTime = TimeSpan.Zero;
    }

    private void TriggerTeslaIllusion(EntityUid player, SchizophreniaComponent comp)
    {
        EndTeslaIllusion();

        var cfg = _proto.Index(comp.Config);
        var origin = _transform.GetMapCoordinates(player);
        var angle = _random.NextAngle();
        var dist = _random.NextFloat(cfg.MinTeslaSpawnRadius, cfg.MaxTeslaSpawnRadius);
        var startPos = origin.Position + angle.ToVec() * dist;

        var frames = cfg.PhantomTeslaSprite is SpriteSpecifier.Rsi rsi &&
                     _resCache.TryGetResource<RSIResource>(SpriteSystem.TextureRoot / rsi.RsiPath, out var rsiRes) &&
                     rsiRes.RSI.TryGetState(rsi.RsiState, out var state)
            ? state.GetFrames(RsiDirection.South)
            : new[] { _sprite.Frame0(cfg.PhantomTeslaSprite) };

        _teslaOverlay = new TeslaApproachOverlay(
            _timing,
            _proto,
            frames,
            origin.MapId,
            startPos,
            player,
            cfg.PhantomTeslaSpeed,
            _timing.CurTime + TimeSpan.FromSeconds(cfg.PhantomTeslaMaxDuration),
            cfg.PhantomTeslaImpactSound);

        _overlayManager.AddOverlay(_teslaOverlay);
    }

    private void UpdateTeslaIllusion(float frameTime)
    {
        if (_teslaOverlay == null)
            return;

        if (!Exists(_teslaOverlay.Target) || _timing.CurTime >= _teslaOverlay.EndTime)
        {
            EndTeslaIllusion();
            return;
        }

        var targetCoords = _transform.GetMapCoordinates(_teslaOverlay.Target);
        if (targetCoords.MapId != _teslaOverlay.MapId)
        {
            EndTeslaIllusion();
            return;
        }

        var diff = targetCoords.Position - _teslaOverlay.WorldPos;
        var dist = diff.Length();

        if (dist <= 0.35f)
        {
            _audio.PlayEntity(_teslaOverlay.ImpactSound, Filter.Local(), _teslaOverlay.Target, false);
            EndTeslaIllusion();
            return;
        }

        _teslaOverlay.WorldPos += (diff / dist) * (_teslaOverlay.Speed * frameTime);
    }

    private void EndTeslaIllusion()
    {
        RemoveOverlay(_teslaOverlay);
        _teslaOverlay = null;
    }

    #endregion

    #region Оверлеи

    private sealed class VignetteTimeBox
    {
        public TimeSpan Start;
        public TimeSpan End;
        public TimeSpan FadeEnd;
    }

    private struct VignetteState
    {
        public SchizophreniaVignetteOverlay? Overlay;
        public VignetteTimeBox? TimeBox;
        public TimeSpan Start;
        public TimeSpan End;
        public TimeSpan FadeEnd;
    }

    private sealed class SchizophreniaVignetteOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        VignetteTimeBox timeBox,
        bool staticEdges) : Overlay
    {
        private readonly ShaderInstance _shader = protoManager.Index(VignetteShader).InstanceUnique();

        public override OverlaySpace Space => OverlaySpace.ScreenSpace;

        protected override void Draw(in OverlayDrawArgs args)
        {
            var now = timing.CurTime;
            if (now >= timeBox.FadeEnd || timeBox.End <= timeBox.Start)
                return;

            var handle = args.ScreenHandle;
            var bounds = args.ViewportBounds;
            var maxPixelRadius = MathF.Sqrt(bounds.Size.LengthSquared) * 0.5f;
            var minSide = MathF.Min(bounds.Width, bounds.Height);

            float innerRadius;
            float outerRadius;
            float alpha = 1.0f;

            if (staticEdges)
            {
                var fadeIn = Math.Clamp((float)((now - timeBox.Start).TotalSeconds / 0.8), 0f, 1f);
                var fadeOut = now > timeBox.End && timeBox.FadeEnd > timeBox.End
                    ? 1f - Math.Clamp((float)((now - timeBox.End).TotalSeconds / (timeBox.FadeEnd - timeBox.End).TotalSeconds), 0f, 1f)
                    : 1f;
                alpha = MathF.Min(fadeIn, fadeOut);
                innerRadius = minSide * 0.16f;
                outerRadius = maxPixelRadius * 0.78f;

                // Усиленное общее затемнение всего экрана
                handle.DrawRect(bounds, Color.Black.WithAlpha(0.55f * alpha));
            }
            else if (timeBox.End > now)
            {
                var progress = Math.Clamp((float)((now - timeBox.Start).TotalSeconds / (timeBox.End - timeBox.Start).TotalSeconds), 0f, 1f);
                var eased = progress * progress * (3f - 2f * progress);
                innerRadius = MathHelper.Lerp(maxPixelRadius * 0.85f, minSide * 0.10f, eased);
                outerRadius = MathHelper.Lerp(maxPixelRadius * 1.25f, minSide * 0.42f, eased);
            }
            else
            {
                var fadeTotal = (timeBox.FadeEnd - timeBox.End).TotalSeconds;
                var fadeProgress = fadeTotal > 0 ? Math.Clamp((float)((now - timeBox.End).TotalSeconds / fadeTotal), 0f, 1f) : 1f;
                var fadeEased = fadeProgress * fadeProgress;
                innerRadius = MathHelper.Lerp(minSide * 0.10f, maxPixelRadius * 1.15f, fadeEased);
                outerRadius = MathHelper.Lerp(minSide * 0.42f, maxPixelRadius * 1.55f, fadeEased);
            }

            _shader.SetParameter("color", Vector3.Zero);
            _shader.SetParameter("time", 0.0f);
            _shader.SetParameter("innerCircleRadius", innerRadius);
            _shader.SetParameter("innerCircleMaxRadius", innerRadius);
            _shader.SetParameter("outerCircleRadius", outerRadius);
            _shader.SetParameter("outerCircleMaxRadius", outerRadius);
            _shader.SetParameter("darknessAlphaOuter", staticEdges ? 0.94f * alpha : 1.0f);

            handle.UseShader(_shader);
            handle.DrawRect(bounds, Color.Black);
            handle.UseShader(null);
        }
    }

    private sealed class ScreenCrashOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        IClyde clyde,
        TimeSpan endTime) : Overlay
    {
        private readonly ShaderInstance _shader = protoManager.Index(BrainTickleShader).InstanceUnique();
        public readonly TimeSpan EndTime = endTime;
        private IRenderTexture? _frozenFrame;
        private bool _captured;

        public override OverlaySpace Space => OverlaySpace.ScreenSpace;
        public override bool RequestScreenTexture => !_captured;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (timing.CurTime >= EndTime)
                return;

            var handle = args.ScreenHandle;
            var bounds = args.ViewportBounds;

            // В первый кадр сохраняем снимок экрана с уже применённым ярко-красным шейдером (mode = 4.0)
            if (!_captured && ScreenTexture != null)
            {
                _captured = true;
                var texSize = ScreenTexture.Size;
                _frozenFrame = clyde.CreateRenderTarget(
                    texSize,
                    new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                    name: "SchizoCrashFrozenFrame");

                _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
                _shader.SetParameter("time", 0f);
                _shader.SetParameter("intensity", 1f);
                _shader.SetParameter("mode", 4f);

                var srcTex = ScreenTexture;
                handle.RenderInRenderTarget(_frozenFrame, () =>
                {
                    handle.UseShader(_shader);
                    handle.DrawTextureRect(srcTex, new UIBox2(Vector2i.Zero, texSize));
                    handle.UseShader(null);
                }, Color.Black);
            }

            if (_frozenFrame == null)
                return;

            var t = (float)timing.CurTime.TotalSeconds;

            // Имитация заедания кадра: дискретный шаг каждые ~70 мс со сдвигом и горизонтальными разрывами
            var tick = MathF.Floor(t * 14f);
            var jitterX = (int)(MathF.Sin(tick * 12.9898f) * 14f);
            var jitterY = (int)(MathF.Cos(tick * 78.233f) * 8f);

            handle.DrawTextureRect(_frozenFrame.Texture, bounds.Translated(new Vector2i(jitterX, jitterY)));

            // Горизонтальная полоса «разрыва» экрана при лаге/краше
            var sliceTop = bounds.Top + (int)(bounds.Height * ((MathF.Sin(tick * 3.7f) + 1f) * 0.35f));
            var sliceHeight = Math.Max(1, (int)(bounds.Height * 0.18f));
            var sliceRect = new UIBox2(bounds.Left, sliceTop, bounds.Right, sliceTop + sliceHeight);

            var srcHeight = _frozenFrame.Size.Y;
            var uvTop = (int)(((float)(sliceTop - bounds.Top) / Math.Max(1, bounds.Height)) * srcHeight);
            var uvBottom = (int)(((float)(sliceTop + sliceHeight - bounds.Top) / Math.Max(1, bounds.Height)) * srcHeight);

            handle.DrawTextureRectRegion(
                _frozenFrame.Texture,
                sliceRect.Translated(new Vector2i((int)(-jitterX * 2.2f), 0)),
                new UIBox2(0, uvTop, _frozenFrame.Size.X, uvBottom));
        }

        protected override void DisposeBehavior()
        {
            base.DisposeBehavior();
            _frozenFrame?.Dispose();
            _frozenFrame = null;
        }
    }

    private sealed class BrainTickleOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        TimeSpan startTime,
        TimeSpan endTime,
        int mode) : Overlay
    {
        private readonly ShaderInstance _shader = protoManager.Index(BrainTickleShader).InstanceUnique();

        public readonly TimeSpan EndTime = endTime;
        public override OverlaySpace Space => OverlaySpace.WorldSpace;
        public override bool RequestScreenTexture => true;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (ScreenTexture == null)
                return;

            var now = timing.CurTime;
            var total = (EndTime - startTime).TotalSeconds;
            if (now >= EndTime || total <= 0)
                return;

            var elapsed = (now - startTime).TotalSeconds;
            var remaining = (EndTime - now).TotalSeconds;
            var intensity = MathF.Min(
                Math.Clamp((float)(elapsed / 0.6), 0f, 1f),
                Math.Clamp((float)(remaining / 1.0), 0f, 1f));

            var handle = args.WorldHandle;
            _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _shader.SetParameter("time", (float)elapsed);
            _shader.SetParameter("intensity", intensity);
            _shader.SetParameter("mode", (float)mode);

            handle.UseShader(_shader);
            handle.DrawRect(args.WorldBounds, Color.White);
            handle.UseShader(null);
        }
    }

    private sealed class TeslaApproachOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        Texture[] frames,
        MapId mapId,
        Vector2 startPos,
        EntityUid target,
        float speed,
        TimeSpan endTime,
        SoundSpecifier impactSound) : Overlay
    {
        private readonly ShaderInstance _unshadedShader = protoManager.Index(UnshadedShader).Instance();

        public readonly MapId MapId = mapId;
        public Vector2 WorldPos = startPos;
        public readonly EntityUid Target = target;
        public readonly float Speed = speed;
        public readonly TimeSpan EndTime = endTime;
        public readonly SoundSpecifier ImpactSound = impactSound;

        public override OverlaySpace Space => OverlaySpace.WorldSpace;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.MapId != MapId || frames.Length == 0)
                return;

            var frameIdx = (int)(timing.CurTime.TotalSeconds / 0.08) % frames.Length;
            var texture = frames[frameIdx];

            var halfSize = texture.Size / (2f * EyeManager.PixelsPerMeter);
            var box = new Box2(WorldPos - halfSize, WorldPos + halfSize);

            args.WorldHandle.UseShader(_unshadedShader);
            args.WorldHandle.DrawTextureRect(texture, box);
            args.WorldHandle.UseShader(null);
        }
    }
    #endregion
}

