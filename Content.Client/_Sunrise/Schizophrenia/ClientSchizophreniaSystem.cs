using System.Numerics;
using Content.Client._Sunrise.Schizophrenia.UI;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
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
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private SchizophreniaAdminWindow? _adminWindow;
    private SpaceHallucinationOverlay? _spaceOverlay;
    private TimeSpan _spaceOverlayEndTime;
    private float? _savedMasterGain;
    private float? _mutedMasterGain;

    private readonly List<(EntityUid Entity, TimeSpan DespawnTime, bool ChasePlayer, EntityUid Target)> _hallucinations = new();
    private readonly List<(EntityUid Victim, TimeSpan RestoreTime)> _fakeSuicides = new();
    private readonly List<int> _unusedSpeechIndices = new();
    private bool _speechPoolInitialized;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<SchizophreniaHallucinationEvent>(OnHallucination);
        SubscribeNetworkEvent<SchizophreniaOpenAdminUiEvent>(OnOpenAdminUi);
        SubscribeNetworkEvent<SchizophreniaClearEffectsEvent>(_ => EndSpaceIllusion());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EndSpaceIllusion();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_spaceOverlay != null && _timing.CurTime >= _spaceOverlayEndTime)
            EndSpaceIllusion();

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

                if (dist <= 0.45f)
                {
                    QueueDel(ent);
                    _hallucinations.RemoveAt(i);
                    continue;
                }

                var step = Vector2.Normalize(diff) * (4.5f * frameTime);
                _transform.SetWorldPosition(ent, mobPos + step);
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
                TriggerFakeSpeech((player, comp), ev.CustomText);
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

    private void TriggerFakeSpeech(Entity<SchizophreniaComponent> player, string? customText = null)
    {
        var hasCustom = !string.IsNullOrWhiteSpace(customText);

        if (!hasCustom)
        {
            if (!_speechPoolInitialized)
            {
                _speechPoolInitialized = true;
                for (var i = 1; i <= player.Comp.SpeechPhraseCount; i++)
                    _unusedSpeechIndices.Add(i);
            }

            if (_unusedSpeechIndices.Count == 0)
            {
                TriggerVoiceInHead(player.Comp);
                return;
            }
        }

        var coords = _transform.GetMapCoordinates(player.Owner);
        var candidates = new List<EntityUid>();

        foreach (var ent in _lookup.GetEntitiesInRange<MobStateComponent>(coords, player.Comp.FakeSpeechRadius))
        {
            if (ent.Owner == player.Owner)
                continue;

            if (!_examine.InRangeUnOccluded(player.Owner, ent.Owner, player.Comp.FakeSpeechRadius))
                continue;

            candidates.Add(ent.Owner);
        }

        if (candidates.Count == 0)
        {
            TriggerVoiceInHead(player.Comp, customText);
            return;
        }

        var speaker = _random.Pick(candidates);
        var playerName = MetaData(player.Owner).EntityName;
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
}
