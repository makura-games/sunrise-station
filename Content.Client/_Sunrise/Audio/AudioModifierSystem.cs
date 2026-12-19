using System.Numerics;
using Content.Client._Sunrise.AnnouncementSpeaker;
using Content.Client.Audio;
using Content.Client.Viewport;
using Content.Client.Weather;
using Content.Shared._Sunrise.Audio;
using Content.Shared.GameTicking;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Итоговый снимок клиентских модификаторов слуха по областям действия.
/// </summary>
public readonly record struct AudioModifierSnapshot(AudioModifierSample World, AudioModifierSample Global)
{
    public static readonly AudioModifierSnapshot Identity = new(AudioModifierSample.Identity, AudioModifierSample.Identity);

    public bool IsIdentity => World.IsIdentity && Global.IsIdentity;
}

/// <summary>
/// Универсальная клиентская система модификаторов слуха (вакуум, оглушение, отсутствие ушей, мировые события).
/// Модифицирует громкость и окклюзию игровых аудиопотоков через хуки <see cref="AudioSystem"/>, не затрагивая
/// пользовательский master gain и потоки с <see cref="IgnoreAudioModifiersComponent"/>.
/// </summary>
public sealed partial class AudioModifierSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<AudioComponent> _audioQuery = default!;
    [Dependency] private EntityQuery<IgnoreAudioModifiersComponent> _ignoreQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly Dictionary<string, AudioModifierEntry> _modifiers = new();
    private readonly List<string> _expiredKeys = new();

    private AudioModifierSnapshot _snapshot = AudioModifierSnapshot.Identity;
    private float _maxRayLength;
    private bool _hasDynamicOrExpiringModifiers;
    private bool _listenerNeedsPerFrameUpdate;
    private bool _suppressIgnoreReprocess;

    /// <summary>
    /// Текущий агрегированный снимок модификаторов.
    /// </summary>
    public AudioModifierSnapshot CurrentSnapshot => _snapshot;

    public override void Initialize()
    {
        base.Initialize();

        UpdatesOutsidePrediction = true;
        UpdatesAfter.Add(typeof(AudioSystem));
        UpdatesAfter.Add(typeof(ContentAudioSystem));
        UpdatesAfter.Add(typeof(StationAnnouncementSystem));
        UpdatesAfter.Add(typeof(WeatherSystem));

        Subs.CVar(_cfg, CVars.AudioRaycastLength, value => _maxRayLength = value, true);

        _audio.ProcessStreamOverride += OnProcessStreamOverride;
        _audio.GetOcclusionOverride += OnGetOcclusionOverride;

        SubscribeLocalEvent<IgnoreAudioModifiersComponent, ComponentStartup>(OnIgnoreChanged);
        SubscribeLocalEvent<IgnoreAudioModifiersComponent, ComponentShutdown>(OnIgnoreChanged);
        SubscribeLocalEvent<IgnoreAudioModifiersComponent, AfterAutoHandleStateEvent>(OnIgnoreAfterState);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnLocalPlayerAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnLocalPlayerDetached);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        _state.OnStateChanged += OnStateChanged;
        _net.Disconnect += OnDisconnected;
    }

    public override void Shutdown()
    {
        _audio.ProcessStreamOverride -= OnProcessStreamOverride;
        _audio.GetOcclusionOverride -= OnGetOcclusionOverride;
        _state.OnStateChanged -= OnStateChanged;
        _net.Disconnect -= OnDisconnected;

        _modifiers.Clear();
        _expiredKeys.Clear();
        _hasDynamicOrExpiringModifiers = false;
        _listenerNeedsPerFrameUpdate = false;
        _snapshot = AudioModifierSnapshot.Identity;

        base.Shutdown();
    }

    /// <summary>
    /// Устанавливает или обновляет именованный модификатор слуха.
    /// </summary>
    public void SetModifier(string id, AudioModifierEntry entry)
    {
        if (entry.Scope == AudioModifierScope.None || entry.ExpiresAt != null && _timing.CurTime >= entry.ExpiresAt.Value)
        {
            RemoveModifier(id);
            return;
        }

        _modifiers[id] = entry;
        UpdateModifierFlags();
        RefreshNow(force: true);
    }

    /// <summary>
    /// Удаляет именованный модификатор слуха.
    /// </summary>
    public bool RemoveModifier(string id)
    {
        if (!_modifiers.Remove(id))
            return false;

        UpdateModifierFlags();
        RefreshNow(force: true);
        return true;
    }

    /// <summary>
    /// Проверяет наличие активного модификатора с указанным идентификатором.
    /// </summary>
    public bool HasModifier(string id) => _modifiers.ContainsKey(id);

    /// <summary>
    /// Очищает все зарегистрированные модификаторы (или только привязанные к игровой сессии).
    /// </summary>
    public void ClearModifiers(bool onlyGameplayBound = false)
    {
        if (_modifiers.Count == 0)
            return;

        var removed = false;
        if (!onlyGameplayBound)
        {
            _modifiers.Clear();
            removed = true;
        }
        else
        {
            _expiredKeys.Clear();
            foreach (var (key, entry) in _modifiers)
            {
                if (entry.ResetOnLeaveGameplay)
                    _expiredKeys.Add(key);
            }

            foreach (var key in _expiredKeys)
            {
                _modifiers.Remove(key);
                removed = true;
            }
            _expiredKeys.Clear();
        }

        if (!removed)
            return;

        UpdateModifierFlags();
        RefreshNow(force: true);
    }

    /// <summary>
    /// Принудительно перечитывает модификаторы с текущей сущности игрока.
    /// </summary>
    public void RefreshListenerModifiers()
    {
        RefreshNow(force: true);
    }

    /// <summary>
    /// Помечает аудиопоток как игнорирующий указанные области модификаторов.
    /// </summary>
    public void MarkIgnored(EntityUid? stream, AudioModifierScope scopes = AudioModifierScope.Gameplay)
    {
        if (stream is not { } uid || !Exists(uid))
            return;

        _suppressIgnoreReprocess = true;
        try
        {
            var ignore = EnsureComp<IgnoreAudioModifiersComponent>(uid);
            ignore.IgnoredScopes = scopes;
        }
        finally
        {
            _suppressIgnoreReprocess = false;
        }

        ReprocessIgnoredStream(uid);
    }

    /// <summary>
    /// Возвращает эффективный модификатор для конкретного аудиопотока с учётом <see cref="IgnoreAudioModifiersComponent"/>.
    /// </summary>
    public AudioModifierSample GetEffectiveModifier(EntityUid entity, AudioComponent component)
    {
        var channelScope = component.Global ? AudioModifierScope.Global : AudioModifierScope.World;
        var sample = component.Global ? _snapshot.Global : _snapshot.World;

        if (_ignoreQuery.TryComp(entity, out var ignore) &&
            ignore.LifeStage < ComponentLifeStage.Stopping &&
            (ignore.IgnoredScopes & channelScope) != 0)
            return AudioModifierSample.Identity;

        return sample;
    }

    /// <summary>
    /// Вычисляет итоговый линейный gain потока с учётом пользовательской громкости потока и модификатора слуха.
    /// </summary>
    public float GetEffectiveGain(EntityUid entity, AudioComponent component)
    {
        return ComputeBaseGain(component) * GetEffectiveModifier(entity, component).Gain;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        RefreshNow(force: false);
    }

    private void RefreshNow(bool force)
    {
        var shouldRecalculate = force || _hasDynamicOrExpiringModifiers || _listenerNeedsPerFrameUpdate;
        var snapshotChanged = false;
        var occlusionChanged = false;
        var globalOcclusionDecreased = false;

        if (shouldRecalculate)
        {
            (snapshotChanged, occlusionChanged, globalOcclusionDecreased) = RecalculateSnapshot(_timing.CurTime);
        }

        if (occlusionChanged || (snapshotChanged && _snapshot.IsIdentity))
        {
            ReprocessAllStreams(globalOcclusionDecreased);
            return;
        }

        if (!_snapshot.IsIdentity)
        {
            ApplyGainToStartedStreams(forceReapply: snapshotChanged);
        }
    }

    private (bool SnapshotChanged, bool OcclusionChanged, bool GlobalOcclusionDecreased) RecalculateSnapshot(TimeSpan now)
    {
        var world = AudioModifierSample.Identity;
        var global = AudioModifierSample.Identity;

        if (_modifiers.Count > 0)
        {
            _expiredKeys.Clear();
            foreach (var (key, entry) in _modifiers)
            {
                if (entry.ExpiresAt != null && now >= entry.ExpiresAt.Value)
                {
                    _expiredKeys.Add(key);
                    continue;
                }

                var sample = entry.Evaluate(now);
                if ((entry.Scope & AudioModifierScope.World) != 0)
                    world = world.Combine(sample);
                if ((entry.Scope & AudioModifierScope.Global) != 0)
                    global = global.Combine(sample);
            }

            if (_expiredKeys.Count > 0)
            {
                foreach (var key in _expiredKeys)
                    _modifiers.Remove(key);
                _expiredKeys.Clear();
                UpdateModifierFlags();
            }
        }

        if (_player.LocalEntity is { } localEntity && !TerminatingOrDeleted(localEntity))
        {
            var ev = new GetListenerAudioModifiersEvent(now);
            RaiseLocalEvent(localEntity, ref ev);
            world = world.Combine(ev.World);
            global = global.Combine(ev.Global);
            _listenerNeedsPerFrameUpdate = ev.RequiresPerFrameUpdate;
        }
        else
        {
            _listenerNeedsPerFrameUpdate = false;
        }

        var next = new AudioModifierSnapshot(world, global);
        var prev = _snapshot;
        _snapshot = next;

        var snapshotChanged = next != prev;
        var occlusionChanged = !next.World.Occlusion.Equals(prev.World.Occlusion) ||
                               !next.Global.Occlusion.Equals(prev.Global.Occlusion);
        var globalOcclusionDecreased = next.Global.Occlusion < prev.Global.Occlusion;

        return (snapshotChanged, occlusionChanged, globalOcclusionDecreased);
    }

    private void UpdateModifierFlags()
    {
        _hasDynamicOrExpiringModifiers = false;
        foreach (var entry in _modifiers.Values)
        {
            if (entry.IsDynamic || entry.ExpiresAt != null)
            {
                _hasDynamicOrExpiringModifiers = true;
                break;
            }
        }
    }

    private void ReprocessAllStreams(bool resetGlobalOcclusion)
    {
        var listener = _audio.GetListenerCoordinates();
        var query = AllEntityQuery<AudioComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (TerminatingOrDeleted(uid) || comp.LifeStage >= ComponentLifeStage.Stopping || !comp.Started)
                continue;

            ProcessStreamCore(uid, comp, xform, listener, resetGlobalOcclusion);
        }
    }

    private void ApplyGainToStartedStreams(bool forceReapply)
    {
        var listener = _audio.GetListenerCoordinates();
        var query = AllEntityQuery<AudioComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (TerminatingOrDeleted(uid) || comp.LifeStage >= ComponentLifeStage.Stopping || !comp.Started)
                continue;

            ApplyGainToStream(uid, comp, xform, listener, forceReapply);
        }
    }

    private void ApplyGainToStream(EntityUid entity, AudioComponent component, TransformComponent xform, MapCoordinates listener, bool forceReapply)
    {
        var mod = GetEffectiveModifier(entity, component);
        if (!forceReapply && mod.IsIdentity)
            return;

        if (component.Global)
        {
            if (xform.MapID != MapId.Nullspace && listener.MapId != xform.MapID)
            {
                SetStreamGain(component, 0f);
                return;
            }

            SetStreamGain(component, ComputeBaseGain(component) * mod.Gain);
            return;
        }

        if (listener.MapId != xform.MapID)
        {
            SetStreamGain(component, 0f);
            return;
        }

        var parentUid = xform.ParentUid;
        var worldPos = (component.Flags & AudioFlags.GridAudio) != 0
            ? _maps.GetGridPosition(parentUid)
            : _transform.GetWorldPosition(entity);

        var distance = (worldPos - listener.Position).Length();
        if (_audio.GetAudioDistance(distance) > component.MaxDistance)
        {
            SetStreamGain(component, 0f);
            return;
        }

        SetStreamGain(component, ComputeBaseGain(component) * mod.Gain);
    }

    private void OnProcessStreamOverride(EntityUid entity, AudioComponent component, TransformComponent xform, MapCoordinates listener)
    {
        ProcessStreamCore(entity, component, xform, listener, resetGlobalOcclusion: false);
    }

    private void ProcessStreamCore(
        EntityUid entity,
        AudioComponent component,
        TransformComponent xform,
        MapCoordinates listener,
        bool resetGlobalOcclusion)
    {
        if (!component.Started)
        {
            component.Started = true;
            component.StartPlaying();
        }

        if (component.Global)
        {
            if (xform.MapID != MapId.Nullspace && listener.MapId != xform.MapID)
            {
                SetStreamGain(component, 0f);
                return;
            }

            var globalMod = GetEffectiveModifier(entity, component);
            SetStreamGain(component, ComputeBaseGain(component) * globalMod.Gain);
            if (resetGlobalOcclusion)
                component.Occlusion = globalMod.Occlusion;
            else if (globalMod.Occlusion > 0f)
                component.Occlusion = MathF.Max(component.Occlusion, globalMod.Occlusion);
            return;
        }

        if (listener.MapId != xform.MapID)
        {
            component.Gain = 0f;
            return;
        }

        var parentUid = xform.ParentUid;
        var worldPos = (component.Flags & AudioFlags.GridAudio) != 0
            ? _maps.GetGridPosition(parentUid)
            : _transform.GetWorldPosition(entity);

        var delta = worldPos - listener.Position;
        var distance = delta.Length();

        if (_audio.GetAudioDistance(distance) > component.MaxDistance)
        {
            component.Gain = 0f;
            return;
        }

        if (distance > 0f && distance < 0.01f)
        {
            worldPos = listener.Position;
            delta = Vector2.Zero;
            distance = 0f;
        }

        var mod = GetEffectiveModifier(entity, component);
        // Сначала выставляем Gain, затем Occlusion — это критично для корректного fallback при отсутствии EFX.
        component.Gain = ComputeBaseGain(component) * mod.Gain;

        var physicalOcclusion = (component.Flags & AudioFlags.NoOcclusion) != 0
            ? 0f
            : ComputePhysicalOcclusion(listener, delta, distance, parentUid);
        component.Occlusion = physicalOcclusion + mod.Occlusion;

        component.Position = worldPos;

        if (_physicsQuery.TryGetComponent(parentUid, out var physicsComp))
        {
            component.Velocity = _physics.GetMapLinearVelocity(parentUid, physicsComp);
        }
    }

    private float OnGetOcclusionOverride(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEnt)
    {
        return ComputePhysicalOcclusion(listener, delta, distance, ignoredEnt) + _snapshot.World.Occlusion;
    }

    private float ComputePhysicalOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEnt)
    {
        if (distance <= 0.1f)
            return 0f;

        var rayLength = MathF.Min(distance, _maxRayLength);
        var ray = new CollisionRay(listener.Position, delta / distance, _audio.OcclusionCollisionMask);
        return _physics.IntersectRayPenetration(listener.MapId, ray, rayLength, ignoredEnt);
    }

    private static void SetStreamGain(AudioComponent component, float targetGain)
    {
        if (!float.IsFinite(targetGain) || targetGain < 0f)
            targetGain = 0f;

        var currentGain = component.Gain;
        if (MathF.Abs(currentGain - targetGain) <= 0.0001f)
            return;

        var wasMuted = currentGain <= 0f;
        component.Gain = targetGain;

        // При подъёме gain с нуля без OpenAL EFX BaseAudioSource сбрасывает priorOcclusion в 1f:
        // повторно применяем текущую окклюзию потока.
        if (wasMuted && targetGain > 0f && component.Occlusion > 0f)
            component.Occlusion = component.Occlusion;
    }

    private static float ComputeBaseGain(AudioComponent component)
    {
        var volume = component.Params.Volume;
        if (!float.IsFinite(volume))
            return 0f;

        return SharedAudioSystem.VolumeToGain(volume);
    }

    private void OnIgnoreChanged<TEvent>(Entity<IgnoreAudioModifiersComponent> entity, ref TEvent args)
    {
        if (_suppressIgnoreReprocess)
            return;

        ReprocessIgnoredStream(entity.Owner);
    }

    private void OnIgnoreAfterState(Entity<IgnoreAudioModifiersComponent> entity, ref AfterAutoHandleStateEvent args)
    {
        ReprocessIgnoredStream(entity.Owner);
    }

    private void ReprocessIgnoredStream(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (!_audioQuery.TryComp(uid, out var audio) ||
            audio.LifeStage >= ComponentLifeStage.Stopping ||
            !audio.Started ||
            !audio.Loaded ||
            !_xformQuery.TryComp(uid, out var xform))
            return;

        ProcessStreamCore(uid, audio, xform, _audio.GetListenerCoordinates(), resetGlobalOcclusion: true);
    }

    private void OnLocalPlayerAttached(LocalPlayerAttachedEvent args)
    {
        RefreshListenerModifiers();
    }

    private void OnLocalPlayerDetached(LocalPlayerDetachedEvent args)
    {
        RefreshListenerModifiers();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        ClearModifiers(onlyGameplayBound: true);
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (args.NewState is not IMainViewportState)
            ClearModifiers(onlyGameplayBound: true);
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        ClearModifiers(onlyGameplayBound: true);
    }
}
