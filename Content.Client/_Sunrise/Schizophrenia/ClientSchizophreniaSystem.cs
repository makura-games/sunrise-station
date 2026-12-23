using System.Numerics;
using Content.Client._Sunrise.Schizophrenia.UI;
using Content.Client.Actions.UI;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Body;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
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
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private ITileDefinitionManager _tileDefManager = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IResourceCache _resCache = default!;

    private TimeSpan _nextRusherStepTime;
    private SoundSpecifier? _activeTeslaImpactSound;

    private float _activeRusherSpeed = 14f;
    private float _activeRusherStepInterval = 0.09f;

    private SchizophreniaAdminWindow? _adminWindow;
    private SpaceHallucinationOverlay? _spaceOverlay;
    private TimeSpan _spaceOverlayEndTime;
    private float? _savedMasterGain;
    private float? _mutedMasterGain;
    private TeslaApproachOverlay? _teslaOverlay;
    private TimeSpan _eyeUiEndTime;
    private TimeSpan _eyeUiStartTime;
    private TimeSpan _eyeUiFadeOutEndTime;
    private EyeVignetteOverlay? _eyeVignetteOverlay;
    private SpriteSpecifier? _activeEyeSprite;
    private string? _activeEyeCustomText;
    private int _eyeUiPhraseCount = 6;
    private EntityUid? _eyeDroneStream;
    private readonly Dictionary<ActionButton, TooltipSupplier?> _savedActionTooltips = new();

    private readonly List<(EntityUid Entity, TimeSpan DespawnTime, bool ChasePlayer, EntityUid Target)> _hallucinations = new();
    private readonly List<(EntityUid Victim, TimeSpan RestoreTime)> _fakeSuicides = new();
    private readonly List<int> _unusedSpeechIndices = new();
    private bool _speechPoolInitialized;
    private static readonly ProtoId<ShaderPrototype> VignetteShader = "GradientCircleMask";
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";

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

        SubscribeNetworkEvent<SchizophreniaHallucinationEvent>(OnHallucination);
        SubscribeNetworkEvent<SchizophreniaOpenAdminUiEvent>(OnOpenAdminUi);
        SubscribeNetworkEvent<SchizophreniaClearEffectsEvent>(_ =>
        {
            EndSpaceIllusion();
            EndEyeUiIllusion();
            EndTeslaIllusion();
        });
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EndSpaceIllusion();
        EndEyeUiIllusion();
        CleanupClientHallucinations();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_eyeVignetteOverlay != null)
        {
            var now = _timing.CurTime;

            if (now < _eyeUiEndTime)
            {
                // Фаза 1: нарастание виньетки и гула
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
                // Фаза 2: глаза в HUD возвращаются, виньетка уходит за экран, гул быстро затухает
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

        for (var i = _hallucinations.Count - 1; i >= 0; i--)
        {
            var (ent, despawn, chase, target) = _hallucinations[i];
            if (!Exists(ent) || _timing.CurTime >= despawn)
            {
                if (Exists(ent))
                    QueueDel(ent);

                _hallucinations.RemoveAt(i);
                continue;
            }

            if (chase && Exists(target))
            {
                var mobPos = _transform.GetMapCoordinates(ent).Position;
                var targetPos = _transform.GetMapCoordinates(target).Position;
                var diff = targetPos - mobPos;
                var dist = diff.Length();

                if (dist <= 0.55f)
                {
                    if (_activeTeslaImpactSound != null)
                        _audio.PlayEntity(_activeTeslaImpactSound, Filter.Local(), target, false);

                    QueueDel(ent);
                    _hallucinations.RemoveAt(i);
                    continue;
                }

                var dir = Vector2.Normalize(diff);
                var step = dir * (_activeRusherSpeed * frameTime);
                _transform.SetWorldPosition(ent, mobPos + step);
                _transform.SetWorldRotation(ent, dir.ToWorldAngle());

                if (_timing.CurTime >= _nextRusherStepTime)
                {
                    _nextRusherStepTime = _timing.CurTime + TimeSpan.FromSeconds(_activeRusherStepInterval);
                    PlayRusherFootstep(ent);
                }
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
                TriggerVoiceInHead(comp, ev.CustomText);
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
                TriggerVoiceInHead(comp);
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
            TriggerVoiceInHead(comp, customText);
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


    private void TriggerVoiceInHead(SchizophreniaComponent comp, string? customText = null)
    {
        var text = !string.IsNullOrWhiteSpace(customText)
            ? customText
            : Loc.GetString($"schizophrenia-voice-{_random.Next(1, 6)}");

        var chatController = _uiManager.GetUIController<ChatUIController>();
        chatController.ProcessChatMessage(new ChatMessage(ChatChannel.Emotes, text, text, NetEntity.Invalid, null));

        if (comp.WhisperSound != null)
            _audio.PlayGlobal(comp.WhisperSound, Filter.Local(), false);
    }

    private void TriggerSpaceIllusion(EntityUid player, float duration)
    {
        _spaceOverlayEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);

        if (_spaceOverlay == null)
        {
            _spaceOverlay = new SpaceHallucinationOverlay(EntityManager, _random, player);
            _overlayManager.AddOverlay(_spaceOverlay);
        }

        if (_savedMasterGain == null)
        {
            var currentGain = _cfg.GetCVar(CCVars.AudioMasterVolume);
            var mutedGain = currentGain * 0.05f;
            _savedMasterGain = currentGain;
            _mutedMasterGain = mutedGain;
            _cfg.SetCVar(CCVars.AudioMasterVolume, mutedGain);
        }
    }

    private void EndSpaceIllusion()
    {
        if (_spaceOverlay != null)
        {
            _overlayManager.RemoveOverlay(_spaceOverlay);
            _spaceOverlay = null;
        }

        if (_savedMasterGain != null && _mutedMasterGain != null)
        {
            var currentGain = _cfg.GetCVar(CCVars.AudioMasterVolume);
            if (MathHelper.CloseTo(currentGain, _mutedMasterGain.Value, 0.001f))
                _cfg.SetCVar(CCVars.AudioMasterVolume, _savedMasterGain.Value);

            _savedMasterGain = null;
            _mutedMasterGain = null;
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
            _eyeVignetteOverlay = new EyeVignetteOverlay(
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
                var idx = _random.Next(1, _eyeUiPhraseCount + 1);
                var title = Loc.GetString($"schizophrenia-eye-ui-name-{idx}");
                var desc = !string.IsNullOrWhiteSpace(_activeEyeCustomText)
                    ? _activeEyeCustomText
                    : Loc.GetString($"schizophrenia-eye-ui-desc-{idx}");

                alert.SetSunriseAlertOverride(_activeEyeSprite, title, desc);
            }
            else
            {
                alert.SetSunriseAlertOverride(null);
            }
        }
        else if (control is ActionButton button && button.Action != null)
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
                if (!_savedActionTooltips.ContainsKey(button))
                {
                    _savedActionTooltips[button] = button.TooltipSupplier;
                    var idx = _random.Next(1, _eyeUiPhraseCount + 1);
                    var title = Loc.GetString($"schizophrenia-eye-ui-name-{idx}");
                    var desc = !string.IsNullOrWhiteSpace(_activeEyeCustomText)
                        ? _activeEyeCustomText
                        : Loc.GetString($"schizophrenia-eye-ui-desc-{idx}");

                    button.TooltipSupplier = _ => new ActionAlertTooltip(
                        FormattedMessage.FromMarkupPermissive(title),
                        FormattedMessage.FromMarkupPermissive(desc));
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
    private sealed class EyeVignetteOverlay : Overlay
    {
        private readonly IGameTiming _timing;
        private readonly Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> _timeProvider;
        private readonly ShaderInstance _shader;

        public override OverlaySpace Space => OverlaySpace.ScreenSpace;

        public EyeVignetteOverlay(
            IGameTiming timing,
            IPrototypeManager protoManager,
            Func<(TimeSpan Start, TimeSpan End, TimeSpan FadeEnd)> timeProvider)
        {
            _timing = timing;
            _timeProvider = timeProvider;
            _shader = protoManager.Index(VignetteShader).InstanceUnique();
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

            if (now < end)
            {
                // Фаза 1: медленное сближение к центру экрана
                var progress = Math.Clamp((float)((now - start).TotalSeconds / (end - start).TotalSeconds), 0f, 1f);
                var eased = progress * progress * (3f - 2f * progress);

                innerRadius = MathHelper.Lerp(maxPixelRadius * 0.85f, minSide * 0.10f, eased);
                outerRadius = MathHelper.Lerp(maxPixelRadius * 1.25f, minSide * 0.42f, eased);
            }
            else
            {
                // Фаза 2: быстрый плавный уход виньетки обратно за пределы экрана (до 145% диагонали)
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

    private void CleanupClientHallucinations()
    {
        for (var i = _hallucinations.Count - 1; i >= 0; i--)
        {
            var (ent, _, _, _) = _hallucinations[i];
            if (Exists(ent))
                QueueDel(ent);
        }

        _hallucinations.Clear();
        _activeTeslaImpactSound = null;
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

