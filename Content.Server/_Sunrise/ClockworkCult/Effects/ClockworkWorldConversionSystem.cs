using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Effects;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Bible.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.GameTicking;
using Content.Shared.Mindshield;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Effects;

/// <summary>
/// Применяет политику культа к нейтральному фронту конверсии мира.
/// </summary>
public sealed partial class ClockworkWorldConversionSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private ClockworkBorgUpgradeSystem _borgUpgrade = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<MindShieldComponent> _mindShieldQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<ClockworkBorgComponent> _clockBorgQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<ClockworkConvertedAiCoreComponent> _convertedAiCoreQuery = default!;
    [Dependency] private EntityQuery<RatvarJusticiarComponent> _ratvarQuery = default!;
    [Dependency] private EntityQuery<ClockworkAnimalComponent> _clockworkAnimalQuery = default!;
    [Dependency] private EntityQuery<GodmodeComponent> _godmodeQuery = default!;
    [Dependency] private ClockworkWaveSystem _waves = default!;

    private readonly HashSet<EntityUid> _waveAffectedMobs = new();
    private readonly WorldConversionEntityIndex _effectCandidates = new();
    private int _effectCursor;
    private int? _effectLimit;
    [Dependency] private ClockworkCultRuleSystem _rules = default!;
    [Dependency] private Robust.Shared.Serialization.Manager.ISerializationManager _serialization = default!;
    private ClockworkConversionProfile _profile = new();
    private ProtoId<WorldConversionMapPrototype>? _activeConversionMap;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WorldConversionWaveStartedEvent>(OnWaveStarted);
        SubscribeLocalEvent<WorldConversionWaveAdvancedEvent>(OnWaveAdvanced);
        SubscribeLocalEvent<WorldConversionWavePlayerReachedEvent>(OnPlayerReached);
        SubscribeLocalEvent<WorldConversionWaveStoppedEvent>(OnWaveStopped);
        SubscribeLocalEvent<WorldConversionMindTransferredEvent>(OnMindTransferred);
        EntityManager.ComponentAdded += OnIndexedComponentAdded;
        EntityManager.ComponentRemoved += OnIndexedComponentRemoved;
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    public override void Shutdown()
    {
        EntityManager.ComponentAdded -= OnIndexedComponentAdded;
        EntityManager.ComponentRemoved -= OnIndexedComponentRemoved;
        base.Shutdown();
    }

    private void OnIndexedComponentAdded(AddedComponentEventArgs args)
    {
        if (args.BaseArgs.Component is MobStateComponent or StationAiCoreComponent)
            _effectCandidates.Add(args.BaseArgs.Owner);
    }

    private void OnIndexedComponentRemoved(RemovedComponentEventArgs args)
    {
        var uid = args.BaseArgs.Owner;
        if (args.BaseArgs.Component is MobStateComponent && !HasComp<StationAiCoreComponent>(uid) ||
            args.BaseArgs.Component is StationAiCoreComponent && !HasComp<MobStateComponent>(uid))
            _effectCandidates.Remove(uid);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _effectCandidates.Clear();
        ResetWave();
    }

    private void ResetWave()
    {
        _activeConversionMap = null;
        _waveAffectedMobs.Clear();
        _effectCursor = 0;
        _effectLimit = null;
    }

    private void OnWaveStarted(WorldConversionWaveStartedEvent ev)
    {
        // Неподходящий запуск также отменяет политику предыдущей волны.
        ResetWave();
        var rule = _rules.GetRule();
        var selectedMap = rule?.ConversionMap ?? ClockworkConversionProfile.DefaultConversionMap;
        if (ev.ConversionMap != selectedMap)
            return;
        _activeConversionMap = selectedMap;
        _profile = rule == null ? new ClockworkConversionProfile() : _serialization.CreateCopy(rule.ConversionProfile, notNullableOverride: true);

        if (ev.ShowVisual)
            ev.VisualWaveId = _waves.SpawnConversionWave(ev.MapId, ev.Epicenter, ev.StartRadius, ev.MaxRadius, ev.Speed);
    }

    private void OnWaveAdvanced(WorldConversionWaveAdvancedEvent ev)
    {
        if (ev.ConversionMap == _activeConversionMap && ev.ApplyEntityEffects)
            ApplyWaveEffectToNonCultists(ev);
    }

    private void OnPlayerReached(WorldConversionWavePlayerReachedEvent ev)
    {
        if (ev.ConversionMap != _activeConversionMap)
            return;

        _audio.PlayGlobal(_profile.WavePassSound, Filter.SinglePlayer(ev.Session), false);
        RaiseNetworkEvent(new ClockworkShaderImpulseEvent(1.0f, 0.30f), ev.Session);
        RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.42f, 0.9f), ev.Session);
    }

    private void OnWaveStopped(WorldConversionWaveStoppedEvent ev)
    {
        ResetWave();
    }

    private void OnMindTransferred(WorldConversionMindTransferredEvent ev)
    {
        if (_clockworkAnimalQuery.HasComp(ev.ConvertedEntity))
            _popup.PopupEntity(Loc.GetString("clockwork-animal-converted-popup"), ev.ConvertedEntity, ev.ConvertedEntity, PopupType.LargeCaution);
    }

    private void ApplyWaveEffectToNonCultists(WorldConversionWaveAdvancedEvent ev)
    {
        // Список пополняется событиями компонентов; кольцо продолжает сохранённый курсор.
        _effectLimit ??= _effectCandidates.Count;
        while (_effectCursor < _effectLimit.Value)
        {
            if (!ev.Budget.TrySpend())
            {
                ev.HasPendingWork = true;
                return;
            }
            if (_effectCandidates[_effectCursor++] is not { } uid || !_xformQuery.TryComp(uid, out var xform))
                continue;
            if (TryComp<MobStateComponent>(uid, out var mobState))
                ApplyMobWaveEffect(uid, mobState, xform, ev);
            if (TryComp<StationAiCoreComponent>(uid, out var aiCore))
                ApplyAiWaveEffect(uid, aiCore, xform, ev);
        }
        _effectCursor = 0;
        _effectLimit = null;
    }

    private void ApplyMobWaveEffect(EntityUid mobUid, MobStateComponent mobState, TransformComponent mobXform,
        WorldConversionWaveAdvancedEvent ev)
    {
        if (mobXform.MapID != ev.MapId ||
            _waveAffectedMobs.Contains(mobUid) ||
            TerminatingOrDeleted(mobUid) ||
            EntityManager.IsQueuedForDeletion(mobUid) ||
            _ghostQuery.HasComponent(mobUid) ||
            _cultistQuery.HasComponent(mobUid) ||
            _clockworkAnimalQuery.HasComponent(mobUid) ||
            _clockBorgQuery.HasComponent(mobUid) ||
            _scarabQuery.HasComponent(mobUid) ||
            _ratvarQuery.HasComponent(mobUid) ||
            _godmodeQuery.HasComponent(mobUid))
        {
            return;
        }

        if (!_mobState.IsAlive(mobUid, mobState))
            return;

        var mobWorldPos = _transform.GetWorldPosition(mobXform, _xformQuery);
        if ((mobWorldPos - ev.Epicenter).LengthSquared() > ev.RadiusSquared)
            return;

        _waveAffectedMobs.Add(mobUid);

        if (_borgQuery.TryGetComponent(mobUid, out var borg))
        {
            if (_borgUpgrade.TryConvertBorgFull((mobUid, borg)))
            {
                _popup.PopupEntity(Loc.GetString("clockwork-wave-borg-converted"), mobUid, mobUid, PopupType.LargeCaution);
            }
            else
            {
                _emp.TryEmpEffects(mobUid, _profile.BorgEmpEnergy, _profile.BorgEmpDuration);
                var borgPetrified = EnsureComp<ClockworkBrassPetrifiedComponent>(mobUid);
                Dirty(mobUid, borgPetrified);
                Spawn(_profile.PetrifyEffectProto, _transform.GetMapCoordinates(mobUid, mobXform));
            }

            return;
        }

        if (!_humanoidQuery.HasComponent(mobUid))
            return;

        _mindShield.GetMindshieldStatus(mobUid, out var isMindshielded, out _);
        var resisted = isMindshielded || _mindShieldQuery.HasComponent(mobUid) || _bibleUserQuery.HasComponent(mobUid);

        if (resisted)
        {
            _stun.TryKnockdown(mobUid, _profile.ResistKnockdownDuration, force: true);
            _damageable.TryChangeDamage(mobUid, _profile.WaveResistDamage, true);
            _popup.PopupEntity(Loc.GetString("clockwork-wave-petrify-resisted"), mobUid, mobUid, PopupType.LargeCaution);
        }
        else
        {
            var petrified = EnsureComp<ClockworkBrassPetrifiedComponent>(mobUid);
            Dirty(mobUid, petrified);
            Spawn(_profile.PetrifyEffectProto, _transform.GetMapCoordinates(mobUid, mobXform));
            _stun.TryAddStunDuration(mobUid, _profile.PetrifyStunDuration);
            _statusEffects.TryAddStatusEffectDuration(mobUid, _profile.MutedStatusEffectProto, _profile.PetrifyMuteDuration);
            _popup.PopupEntity(Loc.GetString("clockwork-wave-petrified-popup"), mobUid, mobUid, PopupType.LargeCaution);
        }
    }

    private void ApplyAiWaveEffect(EntityUid aiCoreUid, StationAiCoreComponent aiCore, TransformComponent aiXform,
        WorldConversionWaveAdvancedEvent ev)
    {
        if (aiXform.MapID != ev.MapId ||
            _waveAffectedMobs.Contains(aiCoreUid) ||
            TerminatingOrDeleted(aiCoreUid) ||
            EntityManager.IsQueuedForDeletion(aiCoreUid) ||
            _convertedAiCoreQuery.HasComponent(aiCoreUid) ||
            _godmodeQuery.HasComponent(aiCoreUid))
        {
            return;
        }

        var aiWorldPos = _transform.GetWorldPosition(aiXform, _xformQuery);
        if ((aiWorldPos - ev.Epicenter).LengthSquared() > ev.RadiusSquared)
            return;

        _waveAffectedMobs.Add(aiCoreUid);
        if (_borgUpgrade.TryConvertStationAiToClockwork((aiCoreUid, aiCore)))
            Spawn(_profile.PetrifyEffectProto, _transform.GetMapCoordinates(aiCoreUid, aiXform));
    }
}
