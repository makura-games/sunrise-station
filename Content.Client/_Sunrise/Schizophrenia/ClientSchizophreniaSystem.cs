using System.Numerics;
using Content.Client._Sunrise.Chat;
using Content.Client._Sunrise.Schizophrenia.UI;
using Content.Client.Actions.UI;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Robust.Client.Audio;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Schizophrenia;

/// <summary>
/// Клиентская система отображения локальных галлюцинаций, видимых только игроку.
/// </summary>
public sealed partial class ClientSchizophreniaSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IUserInterfaceManager _uiManager = default!;
    [Dependency] private IPrototypeManager _protoManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private ITileDefinitionManager _tileDefManager = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IAudioManager _audioManager = default!;

    private static readonly ProtoId<ShaderPrototype> BrainTickleShader = "BrainTickleAcid";
    private static readonly ProtoId<ShaderPrototype> VignetteShader = "GradientCircleMask";
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";

    private SchizophreniaAdminWindow? _adminWindow;
    private readonly HashSet<EntityUid> _hiddenLivingEntities = new();

    #region Состояние визуальных оверлеев и звука
    private EyeUiVignetteOverlay? _eyeVignetteOverlay;
    private SuicideVignetteOverlay? _suicideVignetteOverlay;
    private TimeSpan _suicideVignetteStartTime;
    private TimeSpan _suicideVignetteEndTime;
    private TimeSpan _suicideVignetteFadeOutEndTime;
    private CorpsesVignetteOverlay? _corpsesVignetteOverlay;
    private float? _previousMasterGain;
    private SpaceHallucinationOverlay? _spaceOverlay;
    private TimeSpan _spaceOverlayEndTime;

    private TimeSpan _eyeUiStartTime;
    private TimeSpan _eyeUiEndTime;
    private TimeSpan _eyeUiFadeOutEndTime;
    private SpriteSpecifier? _activeEyeSprite;
    private string? _activeEyeCustomText;
    private int _eyeUiPhraseCount = 6;
    private EntityUid? _eyeDroneStream;
    private readonly Dictionary<ActionButton, TooltipSupplier?> _savedActionTooltips = new();

    private BrainTickleOverlay? _brainTickleOverlay;
    private EntityUid? _brainTickleStream;

    private TeslaApproachOverlay? _teslaOverlay;

    private TimeSpan _corpsesVignetteStartTime;
    private TimeSpan _corpsesVignetteEndTime;
    private TimeSpan _corpsesVignetteFadeOutEndTime;
    private EntityUid? _bloodyCorpsesStream;

    #endregion

    #region Состояние речи и окружения

    private TimeSpan _speechReplaceEndTime;
    private TimeSpan _nextSpeechReplaceAvailableTime;
    private int _speechReplaceListId;
    private string? _speechReplaceCustomText;
    private readonly List<int> _unusedSpeechIndices = new();
    private bool _speechPoolInitialized;
    private bool HasActiveClientHallucination()
    {
        return _spaceOverlay != null ||
               _eyeVignetteOverlay != null ||
               _brainTickleOverlay != null ||
               _teslaOverlay != null ||
               _corpsesVignetteOverlay != null ||
               _suicideVignetteOverlay != null ||
               _hideLivingEndTime != TimeSpan.Zero;
    }

    private TimeSpan _hideLivingEndTime;
    private float _hideLivingRadius = 15f;
    private readonly Dictionary<EntityUid, bool> _hiddenLivingSprites = new();

    private readonly List<(MapCoordinates Coords, TimeSpan PlayTime, SoundSpecifier Sound)> _pendingWallSteps = new();
    private readonly List<(EntityUid Entity, TimeSpan DespawnTime, bool ChasePlayer, EntityUid Target)> _hallucinations = new();
    private readonly List<(EntityUid Victim, TimeSpan RestoreTime)> _fakeSuicides = new();

    #endregion

    /// <summary>
    /// Возвращает true, если у игрока сейчас активна галлюцинация подмены иконок интерфейса на глаз.
    /// </summary>
    public bool IsEyeUiActive => _activeEyeSprite != null && _timing.CurTime < _eyeUiEndTime;

    /// <summary>
    /// Текущий спрайт глаза для подмены иконок интерфейса.
    /// </summary>
    public SpriteSpecifier? ActiveEyeSprite => IsEyeUiActive ? _activeEyeSprite : null;

    /// <summary>
    /// Кастомный текст описания глаза (если задан через админ-меню).
    /// </summary>
    public string? ActiveEyeCustomText => IsEyeUiActive ? _activeEyeCustomText : null;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SunriseChatModifyEvent>(OnChatModify);
        SubscribeNetworkEvent<SchizophreniaHallucinationEvent>(OnHallucination);
        SubscribeNetworkEvent<SchizophreniaOpenAdminUiEvent>(OnOpenAdminUi);
        SubscribeNetworkEvent<SchizophreniaClearEffectsEvent>(_ => ClearAllClientEffects());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ClearAllClientEffects();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_suicideVignetteOverlay != null && _timing.CurTime >= _suicideVignetteFadeOutEndTime)
            EndSuicideVignette();

        if (_brainTickleOverlay != null && _timing.CurTime >= _brainTickleOverlay.EndTime)
            EndBrainTickleIllusion();

        for (var i = _pendingWallSteps.Count - 1; i >= 0; i--)
        {
            var (coords, playTime, sound) = _pendingWallSteps[i];
            if (_timing.CurTime < playTime)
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

        if (_eyeVignetteOverlay != null)
        {
            var now = _timing.CurTime;

            if (now < _eyeUiEndTime)
            {
                SetHudEyeState(true);
                if (_eyeDroneStream != null)
                {
                    var total = (_eyeUiEndTime - _eyeUiStartTime).TotalSeconds;
                    var progress = total > 0
                        ? Math.Clamp((float)((now - _eyeUiStartTime).TotalSeconds / total), 0f, 1f)
                        : 1f;
                    var eased = progress * progress * (3f - 2f * progress);
                    _audio.SetVolume(_eyeDroneStream, MathHelper.Lerp(-24f, 2f, eased));
                }
            }
            else if (now < _eyeUiFadeOutEndTime)
            {
                ClearHudEyeOnly();

                if (_eyeDroneStream != null)
                {
                    var fadeTotal = (_eyeUiFadeOutEndTime - _eyeUiEndTime).TotalSeconds;
                    var fadeProgress = fadeTotal > 0
                        ? Math.Clamp((float)((now - _eyeUiEndTime).TotalSeconds / fadeTotal), 0f, 1f)
                        : 1f;
                    _audio.SetVolume(_eyeDroneStream, MathHelper.Lerp(2f, -45f, fadeProgress));
                }
            }
            else
            {
                EndEyeUiIllusion();
            }
        }

        if (_teslaOverlay != null)
            UpdateTeslaIllusion(frameTime);

        if (_spaceOverlay != null && _timing.CurTime >= _spaceOverlayEndTime)
            EndSpaceIllusion();

        if (_activeEyeSprite != null && _timing.CurTime >= _eyeUiEndTime)
            EndEyeUiIllusion();

        if (_hideLivingEndTime != TimeSpan.Zero)
        {
            if (_timing.CurTime >= _hideLivingEndTime)
                EndHideLivingIllusion();
            else
                UpdateHideLivingIllusion();
        }

        if (_corpsesVignetteOverlay != null && _timing.CurTime >= _corpsesVignetteFadeOutEndTime)
            EndCorpsesVignette();

        for (var i = _hallucinations.Count - 1; i >= 0; i--)
        {
            var (ent, despawn, _, _) = _hallucinations[i];
            if (!Exists(ent) || _timing.CurTime >= despawn)
            {
                if (Exists(ent))
                    QueueDel(ent);

                _hallucinations.RemoveAt(i);
            }
        }

        for (var i = _fakeSuicides.Count - 1; i >= 0; i--)
        {
            var (victim, restoreTime) = _fakeSuicides[i];
            if (!Exists(victim) || _timing.CurTime >= restoreTime)
            {
                if (Exists(victim))
                    _standing.Stand(victim, force: true);

                _fakeSuicides.RemoveAt(i);
            }
        }
    }

    private void ClearAllClientEffects()
    {
        EndSuicideVignette();
        EndSpaceIllusion();
        EndEyeUiIllusion();
        EndTeslaIllusion();
        EndBrainTickleIllusion();
        EndHideLivingIllusion();
        EndCorpsesVignette();

        _speechReplaceEndTime = TimeSpan.Zero;
        _speechReplaceCustomText = null;
        _pendingWallSteps.Clear();
        CleanupClientHallucinations();
    }

    private void OnHallucination(SchizophreniaHallucinationEvent ev)
    {
        var player = GetEntity(ev.Target);
        if (!Exists(player))
            return;

        var comp = CompOrNull<SchizophreniaComponent>(player) ?? new SchizophreniaComponent();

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
                    : _random.NextFloat(comp.MinEyeUiDuration, comp.MaxEyeUiDuration);
                TriggerEyeUiIllusion(comp, duration, ev.CustomText);
                break;

            case HallucinationType.TeslaApproach:
                TriggerTeslaIllusion(player, comp);
                break;

            case HallucinationType.PhantomAirlockSteps:
                TriggerPhantomAirlockSteps(player, comp);
                break;

            case HallucinationType.SpeechReplace:
                var replaceDuration = ev.Duration > 0f
                    ? ev.Duration
                    : comp.SpeechReplaceDuration;
                TriggerSpeechReplace(comp, replaceDuration, ev.CustomText);
                break;

            case HallucinationType.BrainTickle:
                var variant = ev.Variant is >= 1 and <= 3 ? ev.Variant : _random.Next(1, 4);
                switch (variant)
                {
                    case 1:
                        var dur1 = ev.Duration > 0f ? ev.Duration : comp.BrainTickle1Duration;
                        TriggerBrainTickle(comp.BrainTickle1Sound, dur1, mode: 0);
                        break;
                    case 2:
                        var dur2 = ev.Duration > 0f ? ev.Duration : comp.BrainTickle2Duration;
                        TriggerBrainTickle(comp.BrainTickle2Sound, dur2, mode: 1);
                        break;
                    default:
                        var dur3 = ev.Duration > 0f ? ev.Duration : comp.BrainTickle3Duration;
                        TriggerBrainTickle(comp.BrainTickle3Sound, dur3, mode: 2);
                        break;
                }
                break;

            case HallucinationType.BloodyCorpses:
                var corpseDur = ev.Duration > 0f
                    ? ev.Duration
                    : _random.NextFloat(comp.MinCorpsesDuration, comp.MaxCorpsesDuration);
                TriggerHideLivingIllusion(comp, corpseDur);
                break;
            case HallucinationType.FakeSuicide:
                var shockDur = ev.Duration > 0f ? ev.Duration : comp.FakeSuicideVignetteDuration;
                TriggerSuicideVignette(comp.FakeSuicideVignetteInDuration, shockDur);
                break;


        }
    }
    private void OnOpenAdminUi(SchizophreniaOpenAdminUiEvent ev)
    {
        _adminWindow?.Close();
        _adminWindow = new SchizophreniaAdminWindow();
        _adminWindow.OnTogglePressed += () =>
        {
            RaiseNetworkEvent(new SchizophreniaAdminToggleEvent(ev.Target));
        };
        _adminWindow.OnTriggerPressed += (type, customText) =>
        {
            RaiseNetworkEvent(new SchizophreniaAdminTriggerEvent(ev.Target, type, customText));
        };
        _adminWindow.OpenCentered();
    }

    private void TriggerFakeSpeech(EntityUid player, SchizophreniaComponent comp, string? customText = null)
    {
        var hasCustom = !string.IsNullOrWhiteSpace(customText);

        if (!hasCustom)
        {
            if (!_speechPoolInitialized)
            {
                _speechPoolInitialized = true;
                for (var i = 1; i <= comp.SpeechPhraseCount; i++)
                    _unusedSpeechIndices.Add(i);
            }

            if (_unusedSpeechIndices.Count == 0)
            {
                TriggerVoiceInHead(player, comp);
                return;
            }
        }

        var coords = _transform.GetMapCoordinates(player);
        var candidates = new List<EntityUid>();

        foreach (var ent in _lookup.GetEntitiesInRange<MobStateComponent>(coords, comp.FakeSpeechRadius))
        {
            if (ent.Owner == player)
                continue;

            if (!_examine.InRangeUnOccluded(player, ent.Owner, comp.FakeSpeechRadius))
                continue;

            candidates.Add(ent.Owner);
        }

        if (candidates.Count == 0)
        {
            TriggerVoiceInHead(player, comp, customText);
            return;
        }

        var speaker = _random.Pick(candidates);
        var playerName = MetaData(player).EntityName;
        var speakerName = MetaData(speaker).EntityName;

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
            fakeSpeech = Loc.GetString($"schizophrenia-heard-{phraseId}", ("name", playerName));
        }

        var wrapped = Loc.GetString(
            "chat-manager-entity-say-wrap-message",
            ("entityName", speakerName),
            ("verb", Loc.GetString("chat-speech-verb-default")),
            ("fontType", "Default"),
            ("fontSize", 12),
            ("message", FormattedMessage.EscapeText(fakeSpeech)));

        var chatController = _uiManager.GetUIController<ChatUIController>();
        chatController.ProcessChatMessage(new ChatMessage(ChatChannel.Local, fakeSpeech, wrapped, GetNetEntity(speaker), null));
    }


    private void TriggerVoiceInHead(EntityUid player, SchizophreniaComponent comp, string? customText = null)
    {
        string text;
        if (!string.IsNullOrWhiteSpace(customText))
        {
            text = customText;
        }
        else if (_random.Prob(comp.VoiceKillTargetChance) &&
                 TryGetNearbyLivingName(player, comp.FakeSpeechRadius, out var targetName))
        {
            var playerName = MetaData(player).EntityName;
            var phraseId = _random.Next(1, comp.VoiceKillPhraseCount + 1);
            text = Loc.GetString(
                $"schizophrenia-voice-kill-{phraseId}",
                ("player", playerName),
                ("target", targetName));
        }
        else
        {
            text = Loc.GetString($"schizophrenia-voice-{_random.Next(1, 6)}");
        }

        var chatController = _uiManager.GetUIController<ChatUIController>();
        chatController.ProcessChatMessage(new ChatMessage(ChatChannel.Emotes, text, text, NetEntity.Invalid, null));

        if (comp.WhisperSound != null)
            _audio.PlayGlobal(comp.WhisperSound, Filter.Local(), false);
    }
    private bool TryGetNearbyLivingName(EntityUid player, float radius, out string targetName)
    {
        targetName = string.Empty;
        var coords = _transform.GetMapCoordinates(player);
        var candidates = new List<EntityUid>();

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, radius))
        {
            if (mob.Owner == player || HasComp<HallucinationEntityComponent>(mob.Owner))
                continue;

            if (!HasComp<HumanoidProfileComponent>(mob.Owner))
                continue;

            if (!_examine.InRangeUnOccluded(player, mob.Owner, radius))
                continue;

            candidates.Add(mob.Owner);
        }

        if (candidates.Count == 0)
            return false;

        var chosen = _random.Pick(candidates);
        targetName = MetaData(chosen).EntityName;
        return true;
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
        if (_spaceOverlay != null)
        {
            _overlayManager.RemoveOverlay(_spaceOverlay);
            _spaceOverlay = null;
        }

        if (_previousMasterGain != null)
        {
            _audioManager.SetMasterGain(_previousMasterGain.Value);
            _previousMasterGain = null;
        }
    }

    private void TriggerEyeUiIllusion(SchizophreniaComponent comp, float duration, string? customText = null)
    {
        _eyeUiStartTime = _timing.CurTime;
        _eyeUiEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        _eyeUiFadeOutEndTime = _eyeUiEndTime + TimeSpan.FromSeconds(comp.EyeUiFadeOutDuration);
        _activeEyeSprite = comp.EyeUiSprite;
        _activeEyeCustomText = customText;
        _eyeUiPhraseCount = comp.EyeUiPhraseCount;

        _eyeDroneStream = _audio.Stop(_eyeDroneStream);
        _eyeDroneStream = _audio.PlayGlobal(
            comp.EyeUiDroneSound,
            Filter.Local(),
            recordReplay: false,
            AudioParams.Default.WithLoop(true).WithVolume(-24f))?.Entity;

        if (_eyeVignetteOverlay == null)
        {
            _eyeVignetteOverlay = new EyeUiVignetteOverlay(
                _timing,
                _protoManager,
                () => (_eyeUiStartTime, _eyeUiEndTime, _eyeUiFadeOutEndTime));
            _overlayManager.AddOverlay(_eyeVignetteOverlay);
        }

        SetHudEyeState(true);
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

        if (_eyeVignetteOverlay != null)
        {
            _overlayManager.RemoveOverlay(_eyeVignetteOverlay);
            _eyeVignetteOverlay = null;
        }

        _eyeUiStartTime = TimeSpan.Zero;
        _eyeUiEndTime = TimeSpan.Zero;
        _eyeUiFadeOutEndTime = TimeSpan.Zero;
    }

    private void SetHudEyeState(bool active)
    {
        if (_uiManager.ActiveScreen == null)
            return;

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
                    var idx = _random.Next(1, _eyeUiPhraseCount + 1);
                    var title = Loc.GetString($"schizophrenia-eye-ui-name-{idx}");
                    var desc = !string.IsNullOrWhiteSpace(_activeEyeCustomText)
                        ? _activeEyeCustomText
                        : Loc.GetString($"schizophrenia-eye-ui-desc-{idx}");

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

                var isFirstApply = _savedActionTooltips.TryAdd(button, button.TooltipSupplier);

                if (isFirstApply || !string.IsNullOrWhiteSpace(_activeEyeCustomText))
                {
                    var idx = _random.Next(1, _eyeUiPhraseCount + 1);
                    var title = Loc.GetString($"schizophrenia-eye-ui-name-{idx}");
                    var desc = !string.IsNullOrWhiteSpace(_activeEyeCustomText)
                        ? _activeEyeCustomText
                        : Loc.GetString($"schizophrenia-eye-ui-desc-{idx}");

                    button.TooltipSupplier = _ => new ActionAlertTooltip(
                        FormattedMessage.FromMarkupPermissive(title),
                        FormattedMessage.FromMarkupPermissive(desc));

                    button.HideTooltip();
                }

                // Всегда прячем штатные SpriteView, так как ActionButton.UpdateData() мог заново их включить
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
    private static void HideSpriteViewsRecursive(Control control)
    {
        if (control is SpriteView spriteView)
            spriteView.Visible = false;

        foreach (var child in control.Children)
            HideSpriteViewsRecursive(child);
    }
    private void PlayRusherFootstep(EntityUid phantom)
    {
        var coords = _transform.GetMapCoordinates(phantom);
        if (!_map.TryFindGridAt(coords, out var gridUid, out var grid))
            return;

        var tileIndices = _map.WorldToTile(gridUid, grid, coords.Position);
        if (!_map.TryGetTileRef(gridUid, grid, tileIndices, out var tileRef) || tileRef.Tile.IsEmpty)
            return;

        if (_tileDefManager[tileRef.Tile.TypeId] is not ContentTileDefinition tileDef || tileDef.FootstepSounds == null)
            return;

        var audioParams = AudioParams.Default
            .WithVolume(6f)
            .WithPitchScale(1.65f);

        _audio.PlayEntity(tileDef.FootstepSounds, Filter.Local(), phantom, false, audioParams);
    }
    private abstract class BaseVignetteOverlay : Overlay
    {
        private readonly IGameTiming _timing;
        private readonly Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> _timeProvider;
        private readonly ShaderInstance _shader;
        private readonly bool _staticEdges;

        public override OverlaySpace Space => OverlaySpace.ScreenSpace;

        protected BaseVignetteOverlay(
            IGameTiming timing,
            IPrototypeManager protoManager,
            Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> timeProvider,
            bool staticEdges = false)
        {
            _timing = timing;
            _timeProvider = timeProvider;
            _shader = protoManager.Index(VignetteShader).InstanceUnique();
            _staticEdges = staticEdges;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            var (start, end, fadeEnd) = _timeProvider();
            var now = _timing.CurTime;
            if (now >= fadeEnd || end <= start)
                return;

            var handle = args.ScreenHandle;
            var bounds = args.ViewportBounds;

            var maxPixelRadius = MathF.Sqrt(bounds.Size.LengthSquared) * 0.5f;
            var minSide = MathF.Min(bounds.Width, bounds.Height);

            float innerRadius;
            float outerRadius;

            if (_staticEdges)
            {
                var fadeIn = Math.Clamp((float)((now - start).TotalSeconds / 0.8), 0f, 1f);
                var fadeOut = now > end && fadeEnd > end
                    ? 1f - Math.Clamp((float)((now - end).TotalSeconds / (fadeEnd - end).TotalSeconds), 0f, 1f)
                    : 1f;
                var alpha = MathF.Min(fadeIn, fadeOut);

                innerRadius = minSide * 0.42f;
                outerRadius = maxPixelRadius * 1.05f;

                _shader.SetParameter("color", Vector3.Zero);
                _shader.SetParameter("time", 0.0f);
                _shader.SetParameter("innerCircleRadius", innerRadius);
                _shader.SetParameter("innerCircleMaxRadius", innerRadius);
                _shader.SetParameter("outerCircleRadius", outerRadius);
                _shader.SetParameter("outerCircleMaxRadius", outerRadius);
                _shader.SetParameter("darknessAlphaOuter", 0.85f * alpha);

                handle.UseShader(_shader);
                handle.DrawRect(bounds, Color.Black);
                handle.UseShader(null);
                return;
            }

            if (now < end)
            {
                var progress = Math.Clamp((float)((now - start).TotalSeconds / (end - start).TotalSeconds), 0f, 1f);
                var eased = progress * progress * (3f - 2f * progress);

                innerRadius = MathHelper.Lerp(maxPixelRadius * 0.85f, minSide * 0.10f, eased);
                outerRadius = MathHelper.Lerp(maxPixelRadius * 1.25f, minSide * 0.42f, eased);
            }
            else
            {
                var fadeTotal = (fadeEnd - end).TotalSeconds;
                var fadeProgress = fadeTotal > 0
                    ? Math.Clamp((float)((now - end).TotalSeconds / fadeTotal), 0f, 1f)
                    : 1f;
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
            _shader.SetParameter("darknessAlphaOuter", 1.0f);

            handle.UseShader(_shader);
            handle.DrawRect(bounds, Color.Black);
            handle.UseShader(null);
        }
    }

    private sealed class EyeUiVignetteOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> timeProvider)
        : BaseVignetteOverlay(timing, protoManager, timeProvider);

    private sealed class SuicideVignetteOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> timeProvider)
        : BaseVignetteOverlay(timing, protoManager, timeProvider);

    private sealed class CorpsesVignetteOverlay(
        IGameTiming timing,
        IPrototypeManager protoManager,
        Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> timeProvider)
        : BaseVignetteOverlay(timing, protoManager, timeProvider, staticEdges: true);
    private void TriggerPhantomAirlockSteps(EntityUid player, SchizophreniaComponent comp)
    {
        var playerCoords = _transform.GetMapCoordinates(player);
        var hasOccludedSource = TryFindOccludedWallSource(player, out var startCoords);

        if (!hasOccludedSource)
        {
            var angle = _random.NextAngle();
            var dist = _random.NextFloat(5f, 8f);
            startCoords = new MapCoordinates(playerCoords.Position + angle.ToVec() * dist, playerCoords.MapId);
        }

        _pendingWallSteps.Clear();

        if (hasOccludedSource)
        {
            var airlockResolved = _audio.ResolveSound(comp.PhantomAirlockSound);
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

        for (var i = 1; i <= comp.PhantomStepCount; i++)
        {
            var progress = Math.Min(i * 0.55f, Math.Max(0f, distToPlayer - 2.5f));
            var stepPos = startCoords.Position + stepDir * progress;
            var stepCoords = new MapCoordinates(stepPos, startCoords.MapId);
            var playTime = _timing.CurTime + TimeSpan.FromSeconds(0.45f + i * comp.PhantomStepInterval);

            _pendingWallSteps.Add((stepCoords, playTime, comp.PhantomFootstepSound));
        }
    }


    private bool TryFindOccludedWallSource(EntityUid player, out MapCoordinates result)
    {
        var origin = _transform.GetMapCoordinates(player);
        result = origin;

        // 1. Приоритет: ищем реальный шлюз/дверь в радиусе 3.5..11 тайлов, скрытую за стеной
        var hiddenDoors = new List<MapCoordinates>();
        foreach (var door in _lookup.GetEntitiesInRange<DoorComponent>(origin, 11f))
        {
            var doorCoords = _transform.GetMapCoordinates(door.Owner);
            var dist = (doorCoords.Position - origin.Position).Length();
            if (dist < 3.5f)
                continue;

            if (!_examine.InRangeUnOccluded(player, door.Owner, 12f))
                hiddenDoors.Add(doorCoords);
        }

        if (hiddenDoors.Count > 0)
        {
            result = _random.Pick(hiddenDoors);
            return true;
        }

        // 2. Запасной вариант: любая точка пола на станции в 4..9 тайлах за стеной
        if (!_map.TryFindGridAt(origin, out var gridUid, out var grid))
            return false;

        for (var i = 0; i < 30; i++)
        {
            var angle = _random.NextAngle();
            var dist = _random.NextFloat(4f, 9f);
            var candidate = new MapCoordinates(origin.Position + angle.ToVec() * dist, origin.MapId);

            var tileIndices = _map.WorldToTile(gridUid, grid, candidate.Position);
            if (!_map.TryGetTileRef(gridUid, grid, tileIndices, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            if (!_examine.InRangeUnOccluded(player, _transform.ToCoordinates(candidate), 12f))
            {
                result = candidate;
                return true;
            }
        }

        return false;
    }
    private void TriggerSpeechReplace(SchizophreniaComponent comp, float duration, string? customText = null)
    {
        _speechReplaceEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        _nextSpeechReplaceAvailableTime = _timing.CurTime + TimeSpan.FromSeconds(comp.SpeechReplaceCooldown);
        _speechReplaceListId = _random.Next(1, comp.SpeechReplaceListCount + 1);
        _speechReplaceCustomText = customText;
    }

    private void OnChatModify(SunriseChatModifyEvent ev)
    {
        if (ev.Message.Channel != ChatChannel.Local && ev.Message.Channel != ChatChannel.Whisper)
            return;

        var localPlayer = _playerManager.LocalEntity;
        if (localPlayer == null || !Exists(localPlayer.Value))
            return;

        var sender = GetEntity(ev.Message.SenderEntity);
        if (!Exists(sender) || sender == localPlayer.Value || !HasComp<MobStateComponent>(sender))
            return;

        var now = _timing.CurTime;
        var hasSchizo = TryComp<SchizophreniaComponent>(localPlayer.Value, out var existingComp);
        var comp = existingComp ?? new SchizophreniaComponent();

        if (now >= _speechReplaceEndTime)
        {
            if (!hasSchizo || now < _nextSpeechReplaceAvailableTime || HasActiveClientHallucination())
                return;

            if (!_random.Prob(comp.SpeechReplaceChance))
                return;

            TriggerSpeechReplace(comp, comp.SpeechReplaceDuration);
        }

        var playerName = MetaData(localPlayer.Value).EntityName;
        var speakerName = MetaData(sender).EntityName;

        string replacedText;
        if (!string.IsNullOrWhiteSpace(_speechReplaceCustomText))
        {
            replacedText = _speechReplaceCustomText;
        }
        else
        {
            var phraseId = _random.Next(1, comp.SpeechReplacePhrasesPerList + 1);
            replacedText = Loc.GetString($"schizophrenia-replace-{_speechReplaceListId}-{phraseId}", ("name", playerName));
        }

        var verbKey = ev.Message.Channel == ChatChannel.Whisper
            ? "chat-speech-verb-whisper"
            : "chat-speech-verb-default";

        var wrapped = Loc.GetString(
            "chat-manager-entity-say-wrap-message",
            ("entityName", speakerName),
            ("verb", Loc.GetString(verbKey)),
            ("fontType", "Default"),
            ("fontSize", ev.Message.Channel == ChatChannel.Whisper ? 10 : 12),
            ("message", FormattedMessage.EscapeText(replacedText)));

        ev.Message.Message = replacedText;
        ev.Message.WrappedMessage = wrapped;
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
            _protoManager,
            now,
            now + TimeSpan.FromSeconds(duration),
            mode);

        _overlayManager.AddOverlay(_brainTickleOverlay);
    }

    private void EndBrainTickleIllusion()
    {
        _brainTickleStream = _audio.Stop(_brainTickleStream);

        if (_brainTickleOverlay != null)
        {
            _overlayManager.RemoveOverlay(_brainTickleOverlay);
            _brainTickleOverlay = null;
        }
    }

    private sealed class BrainTickleOverlay : Overlay
    {
        private readonly IGameTiming _timing;
        private readonly ShaderInstance _shader;
        private readonly TimeSpan _startTime;
        public readonly TimeSpan EndTime;
        private readonly int _mode;

        public override OverlaySpace Space => OverlaySpace.WorldSpace;
        public override bool RequestScreenTexture => true;

        public BrainTickleOverlay(
            IGameTiming timing,
            IPrototypeManager protoManager,
            TimeSpan startTime,
            TimeSpan endTime,
            int mode)
        {
            _timing = timing;
            _shader = protoManager.Index(BrainTickleShader).InstanceUnique();
            _startTime = startTime;
            EndTime = endTime;
            _mode = mode;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (ScreenTexture == null)
                return;

            var now = _timing.CurTime;
            var total = (EndTime - _startTime).TotalSeconds;
            if (now >= EndTime || total <= 0)
                return;

            var elapsed = (now - _startTime).TotalSeconds;
            var remaining = (EndTime - now).TotalSeconds;

            // Плавный вход (0.6 сек) и плавный выход (1.0 сек)
            var fadeIn = Math.Clamp((float)(elapsed / 0.6), 0f, 1f);
            var fadeOut = Math.Clamp((float)(remaining / 1.0), 0f, 1f);
            var intensity = MathF.Min(fadeIn, fadeOut);

            var handle = args.WorldHandle;
            _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _shader.SetParameter("time", (float)elapsed);
            _shader.SetParameter("intensity", intensity);
            _shader.SetParameter("mode", (float)_mode);

            handle.UseShader(_shader);
            handle.DrawRect(args.WorldBounds, Color.White);
            handle.UseShader(null);
        }
    }
    private void TriggerSuicideVignette(float inDuration, float outDuration)
    {
        EndSuicideVignette();

        var now = _timing.CurTime;
        _suicideVignetteStartTime = now;
        _suicideVignetteEndTime = now + TimeSpan.FromSeconds(inDuration);
        _suicideVignetteFadeOutEndTime = _suicideVignetteEndTime + TimeSpan.FromSeconds(outDuration);

        _suicideVignetteOverlay = new SuicideVignetteOverlay(
            _timing,
            _protoManager,
            () => (_suicideVignetteStartTime, _suicideVignetteEndTime, _suicideVignetteFadeOutEndTime));
        _overlayManager.AddOverlay(_suicideVignetteOverlay);
    }

    private void EndSuicideVignette()
    {
        if (_suicideVignetteOverlay != null)
        {
            _overlayManager.RemoveOverlay(_suicideVignetteOverlay);
            _suicideVignetteOverlay = null;
        }

        _suicideVignetteStartTime = TimeSpan.Zero;
        _suicideVignetteEndTime = TimeSpan.Zero;
        _suicideVignetteFadeOutEndTime = TimeSpan.Zero;
    }
    private void TriggerHideLivingIllusion(SchizophreniaComponent comp, float duration)
    {
        EndHideLivingIllusion();
        EndCorpsesVignette();

        if (comp.BloodyCorpsesSound != null)
        {
            _bloodyCorpsesStream = _audio.PlayGlobal(
                comp.BloodyCorpsesSound,
                Filter.Local(),
                recordReplay: false,
                AudioParams.Default.WithVolume(2f))?.Entity;
        }

        _corpsesVignetteStartTime = _timing.CurTime;
        _corpsesVignetteEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        _corpsesVignetteFadeOutEndTime = _corpsesVignetteEndTime + TimeSpan.FromSeconds(comp.CorpsesFadeOutDuration);

        _corpsesVignetteOverlay = new CorpsesVignetteOverlay(
            _timing,
            _protoManager,
            () => (_corpsesVignetteStartTime, _corpsesVignetteEndTime, _corpsesVignetteFadeOutEndTime));
        _overlayManager.AddOverlay(_corpsesVignetteOverlay);

        _hideLivingRadius = comp.HideLivingRadius;
        _hideLivingEndTime = _corpsesVignetteEndTime;
        UpdateHideLivingIllusion();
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
            if (uid == localPlayer.Value || HasComp<HallucinationEntityComponent>(uid))
                continue;

            if (mob.Comp.CurrentState == MobState.Dead)
                continue;

            if (!TryComp<SpriteComponent>(uid, out var sprite) || !sprite.Visible)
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
            if (Exists(uid) && TryComp<SpriteComponent>(uid, out var sprite))
                _sprite.SetVisible((uid, sprite), true);
        }

        _hiddenLivingEntities.Clear();
        _hideLivingEndTime = TimeSpan.Zero;
    }
    private void EndCorpsesVignette()
    {
        if (_corpsesVignetteOverlay != null)
        {
            _overlayManager.RemoveOverlay(_corpsesVignetteOverlay);
            _corpsesVignetteOverlay = null;
        }

        _corpsesVignetteStartTime = TimeSpan.Zero;
        _corpsesVignetteEndTime = TimeSpan.Zero;
        _corpsesVignetteFadeOutEndTime = TimeSpan.Zero;
    }

    private void CleanupClientHallucinations()
    {
        for (var i = _hallucinations.Count - 1; i >= 0; i--)
        {
            var (ent, _, _, _) = _hallucinations[i];
            if (Exists(ent))
                QueueDel(ent);
        }

        _hallucinations.Clear();
    }
    private void TriggerTeslaIllusion(EntityUid player, SchizophreniaComponent comp)
    {
        EndTeslaIllusion();

        var origin = _transform.GetMapCoordinates(player);
        var angle = _random.NextAngle();
        var dist = _random.NextFloat(comp.MinTeslaSpawnRadius, comp.MaxTeslaSpawnRadius);
        var startPos = origin.Position + angle.ToVec() * dist;

        Texture[] frames;
        if (comp.PhantomTeslaSprite is SpriteSpecifier.Rsi rsi &&
            _resCache.TryGetResource<RSIResource>(SpriteSystem.TextureRoot / rsi.RsiPath, out var rsiRes) &&
            rsiRes.RSI.TryGetState(rsi.RsiState, out var state))
        {
            frames = state.GetFrames(RsiDirection.South);

        }
        else
        {
            frames = [_sprite.Frame0(comp.PhantomTeslaSprite)];
        }

        _teslaOverlay = new TeslaApproachOverlay(
            _timing,
            _protoManager,
            frames,
            origin.MapId,
            startPos,
            player,
            comp.PhantomTeslaSpeed,
            _timing.CurTime + TimeSpan.FromSeconds(comp.PhantomTeslaMaxDuration),
            comp.PhantomTeslaImpactSound);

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

        var dir = diff / dist;
        _teslaOverlay.WorldPos += dir * (_teslaOverlay.Speed * frameTime);
    }

    private void EndTeslaIllusion()
    {
        if (_teslaOverlay != null)
        {
            _overlayManager.RemoveOverlay(_teslaOverlay);
            _teslaOverlay = null;
        }
    }

    private sealed class TeslaApproachOverlay : Overlay
    {
        private readonly IGameTiming _timing;
        private readonly ShaderInstance _unshadedShader;
        private readonly Texture[] _frames;
        public readonly MapId MapId;
        public Vector2 WorldPos;
        public readonly EntityUid Target;
        public readonly float Speed;
        public readonly TimeSpan EndTime;
        public readonly SoundSpecifier ImpactSound;

        public override OverlaySpace Space => OverlaySpace.WorldSpace;

        public TeslaApproachOverlay(
            IGameTiming timing,
            IPrototypeManager protoManager,
            Texture[] frames,
            MapId mapId,
            Vector2 startPos,
            EntityUid target,
            float speed,
            TimeSpan endTime,
            SoundSpecifier impactSound)
        {
            _timing = timing;
            _unshadedShader = protoManager.Index(UnshadedShader).Instance();
            _frames = frames;
            MapId = mapId;
            WorldPos = startPos;
            Target = target;
            Speed = speed;
            EndTime = endTime;
            ImpactSound = impactSound;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.MapId != MapId || _frames.Length == 0)
                return;

            var frameIdx = (int)(_timing.CurTime.TotalSeconds / 0.08) % _frames.Length;
            var texture = _frames[frameIdx];

            var halfSize = texture.Size / (2f * EyeManager.PixelsPerMeter);
            var box = new Box2(WorldPos - halfSize, WorldPos + halfSize);

            args.WorldHandle.UseShader(_unshadedShader);
            args.WorldHandle.DrawTextureRect(texture, box);
            args.WorldHandle.UseShader(null);
        }
    }
}

