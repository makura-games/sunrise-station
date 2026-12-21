using System.Numerics;
using Content.Client._Sunrise.Schizophrenia.UI;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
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
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private IPrototypeManager _protoManager = default!;
    [Dependency] private PointLightSystem _pointLight = default!;

    private SchizophreniaAdminWindow? _adminWindow;
    private SpaceHallucinationOverlay? _spaceOverlay;
    private TimeSpan _spaceOverlayEndTime;
    private EntityUid _spacePlayer;
    private float? _savedMasterGain;

    private readonly HashSet<EntityUid> _hiddenEntities = new();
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

        if (_spaceOverlay != null)
        {
            if (_timing.CurTime >= _spaceOverlayEndTime)
                EndSpaceIllusion();
            else
                UpdateSpaceHiddenEntities();
        }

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

        // Используем существующий компонент или временный шаблон для разовых админ-триггеров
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
    private void TriggerFakeSuicide(Entity<SchizophreniaComponent> player)
    {
        var coords = _transform.GetMapCoordinates(player.Owner);
        var candidates = new List<EntityUid>();

        // 1. Сначала ищем только людей/гуманоидов в прямой видимости
        foreach (var ent in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(coords, player.Comp.FakeSpeechRadius))
        {
            if (ent.Owner != player.Owner && _examine.InRangeUnOccluded(player.Owner, ent.Owner, player.Comp.FakeSpeechRadius))
                candidates.Add(ent.Owner);
        }

        // 2. Если рядом нет людей, но есть животные/другие мобы — берём их
        if (candidates.Count == 0)
        {
            foreach (var ent in _lookup.GetEntitiesInRange<MobStateComponent>(coords, player.Comp.FakeSpeechRadius))
            {
                if (ent.Owner != player.Owner && _examine.InRangeUnOccluded(player.Owner, ent.Owner, player.Comp.FakeSpeechRadius))
                    candidates.Add(ent.Owner);
            }
        }

        var victim = _random.Pick(candidates);
        var victimCoords = _transform.GetMapCoordinates(victim);

        _audio.PlayGlobal(player.Comp.FakeGunshotSound, Filter.Local(), false);
        _standing.Down(victim, playSound: false, dropHeldItems: false);

        var blood = Spawn(player.Comp.BloodPuddlePrototype, victimCoords);
        _hallucinations.Add((blood, _timing.CurTime + TimeSpan.FromSeconds(6f), false, EntityUid.Invalid));
        _fakeSuicides.Add((victim, _timing.CurTime + TimeSpan.FromSeconds(6f)));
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

    private void SpawnHallucinationEntity(EntityUid player, List<EntProtoId> protos, float distance, float duration, bool chase)
    {
        if (protos.Count == 0)
            return;

        var proto = _random.Pick(protos);
        if (!_protoManager.HasIndex<EntityPrototype>(proto))
            return;

        var coords = _transform.GetMapCoordinates(player);
        var offset = _random.NextAngle().ToVec() * distance;
        var spawnCoords = new MapCoordinates(coords.Position + offset, coords.MapId);

        var fake = Spawn(proto, spawnCoords);
        _hallucinations.Add((fake, _timing.CurTime + TimeSpan.FromSeconds(duration), chase, player));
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
        _spacePlayer = player;
        _spaceOverlayEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);

        if (_spaceOverlay == null)
        {
            _spaceOverlay = new SpaceHallucinationOverlay(EntityManager, _random, player);
            _overlayManager.AddOverlay(_spaceOverlay);
        }

        if (_savedMasterGain == null)
        {
            _savedMasterGain = _cfg.GetCVar(CCVars.AudioMasterVolume);
            _cfg.SetCVar(CCVars.AudioMasterVolume, _savedMasterGain.Value * 0.05f);
        }

        UpdateSpaceHiddenEntities();
    }

    private void UpdateSpaceHiddenEntities()
    {
        if (!Exists(_spacePlayer))
            return;

        var playerPos = _transform.GetMapCoordinates(_spacePlayer).Position;

        var spriteQuery = AllEntityQuery<SpriteComponent, TransformComponent>();
        while (spriteQuery.MoveNext(out var uid, out var sprite, out _))
        {
            if (!sprite.Visible || IsSelfOrEquipment(uid, _spacePlayer))
                continue;

            if ((_transform.GetMapCoordinates(uid).Position - playerPos).LengthSquared() > 400f)
                continue;

            _sprite.SetVisible((uid, sprite), false);
            _hiddenEntities.Add(uid);
        }

        var lightQuery = AllEntityQuery<PointLightComponent>();
        while (lightQuery.MoveNext(out var uid, out var light))
        {
            if (!light.Enabled || IsSelfOrEquipment(uid, _spacePlayer))
                continue;

            if ((_transform.GetMapCoordinates(uid).Position - playerPos).LengthSquared() > 400f)
                continue;

            _pointLight.SetEnabled(uid, false, light);
            _disabledLights.Add(uid);
        }
    }


    private bool IsSelfOrEquipment(EntityUid target, EntityUid player)
    {
        var current = target;
        while (current != EntityUid.Invalid)
        {
            if (current == player)
                return true;

            current = Transform(current).ParentUid;
        }

        return false;
    }

    private void EndSpaceIllusion()
    {
        if (_spaceOverlay != null)
        {
            _overlayManager.RemoveOverlay(_spaceOverlay);
            _spaceOverlay = null;
        }

        if (_savedMasterGain != null)
        {
            _cfg.SetCVar(CCVars.AudioMasterVolume, _savedMasterGain.Value);
            _savedMasterGain = null;
        }

        foreach (var ent in _hiddenEntities)
        {
            if (Exists(ent) && TryComp<SpriteComponent>(ent, out var sprite))
                _sprite.SetVisible((ent, sprite), true);
        }

        _hiddenEntities.Clear();

        foreach (var uid in _disabledLights)
        {
            if (Exists(uid) && TryComp<PointLightComponent>(uid, out var light))
                _pointLight.SetEnabled(uid, true, light);
        }

        _disabledLights.Clear();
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
    private readonly HashSet<EntityUid> _disabledLights = new();
}

