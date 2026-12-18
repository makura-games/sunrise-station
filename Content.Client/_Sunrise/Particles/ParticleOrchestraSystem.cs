using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Events;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.Timing;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Разворачивает оркестры в эмиттеры частиц с учётом качества, точек привязки и направления.
/// </summary>
/// <remarks>
/// Одноразовые оркестры запускаются через <c>Play</c> и завершаются сами.
/// Управляемые запускаются через <c>Start</c>: владелец хранит экземпляр и обязан вызвать <see cref="Stop"/>.
/// </remarks>
public sealed partial class ParticleOrchestraSystem : SharedParticleOrchestraSystem
{
    [Dependency] private ParticleSystem _particles = default!;
    [Dependency] private ParticleVisualAnchorSystem _anchors = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IClientGameTiming _timing = default!;

    private const int MaxPendingLayers = 512;

    /// <summary>Как часто проверяются потерянные эмиттеры управляемых оркестров, в секундах.</summary>
    private const float RestoreInterval = 1f;

    // Как и у всплывающих сообщений, ограничиваем срок хранения неподтверждённых запусков.
    private const int PredictionHistorySeconds = 10;

    private readonly List<PendingLayer> _pendingLayers = [];
    private readonly List<PredictedPlay> _predictedPlays = [];

    // Управляемые оркестры с постоянными слоями: их эмиттеры восстанавливаются, если пропали.
    private readonly List<ActiveParticleOrchestra> _managed = [];
    private float _restoreAccumulator;

    public override void Shutdown()
    {
        base.Shutdown();

        _pendingLayers.Clear();
        _managed.Clear();
        _predictedPlays.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        for (var index = _pendingLayers.Count - 1; index >= 0; index--)
        {
            var pending = _pendingLayers[index];
            pending.Remaining -= frameTime;
            if (pending.Remaining > 0f)
                continue;

            _pendingLayers.RemoveAt(index);
            SpawnLayer(pending.Layer, pending.Instance);
        }

        PruneExpiredPredictedPlays();

        _restoreAccumulator += frameTime;
        if (_restoreAccumulator < RestoreInterval)
            return;

        _restoreAccumulator = 0f;
        RestoreManaged();
    }

    [SubscribeLocalEvent]
    private void OnParticlePanic(ref ParticlePanicEvent args)
    {
        // Сохраняем историю предсказаний, иначе поздняя серверная копия вернёт уже погашенный эффект.
        StopAll();
    }

    [SubscribeNetworkEvent]
    private void OnPlayOrchestra(PlayParticleOrchestraEvent args)
    {
        if (!CanPlayOneShot(args.Specifier))
            return;

        if (args.PredictedBy is { } user &&
            _predictedPlays.Remove(new PredictedPlay(
                args.Tick,
                user,
                args.Source,
                args.Specifier.Orchestra,
                args.PredictionKey)))
        {
            return;
        }

        PlayResolved(
            args.Specifier,
            args.Coordinates,
            ResolveNetworkEntity(args.Source),
            ResolveNetworkEntity(args.Target),
            args.Movement);
    }

    // Слои и эффекты могли измениться: эмиттеры создаются заново при ближайшей проверке.
    protected override void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        base.OnPrototypesReloaded(args);

        var effectsChanged = args.WasModified<ParticleEffectPrototype>();
        args.TryGetModified<ParticleOrchestraPrototype>(out var changed);
        if (changed == null && !effectsChanged)
            return;

        // Очередь хранит ссылки на старые слои, в том числе у одноразовых оркестров вне _managed.
        if (changed != null)
            _pendingLayers.RemoveAll(pending => changed.Contains(pending.Instance.Orchestra));

        for (var index = _managed.Count - 1; index >= 0; index--)
        {
            var instance = _managed[index];
            if (!effectsChanged && changed?.Contains(instance.Orchestra) != true)
                continue;

            if (!ProtoMan.HasIndex(instance.Orchestra))
            {
                Stop(instance);
                continue;
            }

            StopEmitters(instance);
        }

        _restoreAccumulator = RestoreInterval;
    }

    protected override void PlayPredictedResolved(
        ParticleOrchestraSpecifier specifier,
        MapCoordinates coordinates,
        EntityUid? source,
        EntityUid? user,
        EntityUid? target,
        Vector2 movement,
        int predictionKey)
    {
        if (user is not { } local || local != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        if (!PlayResolved(specifier, coordinates, source, target, movement))
            return;

        _predictedPlays.Add(new PredictedPlay(
            _timing.CurTick,
            GetNetEntity(local),
            GetNetEntity(source),
            specifier.Orchestra,
            predictionKey));
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр на сущности, только на этом клиенте.
    /// </summary>
    public void Play(
        ProtoId<ParticleOrchestraPrototype> orchestraId,
        EntityUid source,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        Vector2 spawnOffset = default)
    {
        if (TerminatingOrDeleted(source))
            return;

        PlayAt(
            orchestraId,
            TransformSystem.GetMapCoordinates(source),
            source,
            target,
            movement,
            colorOverride,
            intensity,
            spawnOffset);
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр в точке карты, только на этом клиенте.
    /// </summary>
    public void PlayAt(
        ProtoId<ParticleOrchestraPrototype> orchestraId,
        MapCoordinates coordinates,
        EntityUid? source = null,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        Vector2 spawnOffset = default)
    {
        if (!CanPlayOneShot(orchestraId))
            return;

        StartAt(orchestraId, coordinates, source, target, movement, colorOverride, intensity, spawnOffset: spawnOffset);
    }

    /// <summary>
    /// Запускает управляемый оркестр с настройками из прототипа сущности.
    /// </summary>
    public ActiveParticleOrchestra? Start(
        ParticleOrchestraSpecifier specifier,
        EntityUid source,
        EntityUid? target = null,
        Vector2 movement = default,
        ParticleRuntimeOverrides? runtimeOverrides = null,
        Vector2 spawnOffset = default)
    {
        var sourceColor = ResolveColorSource(specifier.ColorSource, source, target) ?? specifier.FallbackColor;
        var colorOverride = ResolveColorOverride(specifier.ColorOverride, sourceColor);
        return Start(
            specifier.Orchestra,
            source,
            target,
            movement,
            colorOverride,
            specifier.Intensity,
            runtimeOverrides,
            spawnOffset + specifier.SpawnOffset);
    }

    /// <summary>
    /// Запускает управляемый оркестр на сущности.
    /// </summary>
    /// <returns>Экземпляр для <see cref="Stop"/> или <c>null</c>, если оркестр не запустился.</returns>
    public ActiveParticleOrchestra? Start(
        ProtoId<ParticleOrchestraPrototype> orchestraId,
        EntityUid source,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        ParticleRuntimeOverrides? runtimeOverrides = null,
        Vector2 spawnOffset = default)
    {
        if (TerminatingOrDeleted(source))
            return null;

        return StartAt(
            orchestraId,
            TransformSystem.GetMapCoordinates(source),
            source,
            target,
            movement,
            colorOverride,
            intensity,
            runtimeOverrides,
            spawnOffset);
    }

    /// <summary>
    /// Запускает управляемый оркестр в точке карты; источник и цель остаются контекстом для слоёв.
    /// </summary>
    /// <returns>Экземпляр для <see cref="Stop"/> или <c>null</c>, если оркестр не запустился.</returns>
    public ActiveParticleOrchestra? StartAt(
        ProtoId<ParticleOrchestraPrototype> orchestraId,
        MapCoordinates coordinates,
        EntityUid? source = null,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        ParticleRuntimeOverrides? runtimeOverrides = null,
        Vector2 spawnOffset = default)
    {
        if (!ProtoMan.TryIndex(orchestraId, out var orchestra))
        {
            Log.Error($"Particle orchestra '{orchestraId}' does not exist");
            return null;
        }

        var normalizedIntensity = NormalizeIntensity(intensity);
        if (normalizedIntensity < MinimumIntensity)
            return null;

        var context = new ActiveParticleOrchestraContext(
            coordinates,
            source,
            target,
            movement,
            colorOverride,
            normalizedIntensity,
            runtimeOverrides == null ? null : new ParticleRuntimeOverrides(runtimeOverrides),
            spawnOffset);
        var instance = new ActiveParticleOrchestra(orchestraId, context);

        var persistent = false;
        var scheduled = false;
        foreach (var layer in orchestra.Layers)
        {
            persistent = persistent || IsRestorable(layer, context);

            if (layer.Delay <= TimeSpan.Zero)
            {
                SpawnLayer(layer, instance);
            }
            else if (_pendingLayers.Count < MaxPendingLayers)
            {
                _pendingLayers.Add(new PendingLayer(layer, instance, (float)layer.Delay.TotalSeconds));
                scheduled = true;
            }
        }

        // Если запуск не создал и не запланировал ни одного слоя, серверная копия ещё может его показать.
        if (!persistent && !scheduled && instance.Emitters.Count == 0)
            return null;

        if (persistent)
            _managed.Add(instance);

        return instance;
    }

    /// <summary>
    /// Останавливает все работающие и отложенные слои оркестра.
    /// </summary>
    public void Stop(ActiveParticleOrchestra? instance)
    {
        if (instance == null || instance.IsStopped)
            return;

        instance.IsStopped = true;
        _managed.Remove(instance);
        for (var index = _pendingLayers.Count - 1; index >= 0; index--)
        {
            if (ReferenceEquals(_pendingLayers[index].Instance, instance))
                _pendingLayers.RemoveAt(index);
        }

        StopEmitters(instance);
    }

    /// <summary>
    /// Отменяет отложенные запуски и восстановление постоянных слоёв при аварийной остановке.
    /// </summary>
    public void StopAll()
    {
        foreach (var pending in _pendingLayers)
        {
            pending.Instance.IsStopped = true;
            StopEmitters(pending.Instance);
        }

        foreach (var instance in _managed)
        {
            instance.IsStopped = true;
            StopEmitters(instance);
        }

        _pendingLayers.Clear();
        _managed.Clear();
        _restoreAccumulator = 0f;
    }

    /// <summary>
    /// Меняет общий множитель интенсивности всех слоёв.
    /// </summary>
    public void UpdateIntensity(ActiveParticleOrchestra? instance, float intensity)
    {
        if (instance == null || instance.IsStopped)
            return;

        instance.Context.Intensity = NormalizeIntensity(intensity);
        foreach (var active in instance.Emitters)
        {
            ParticleSystem.UpdateIntensity(
                active.Emitter,
                instance.Context.Intensity * Math.Max(0f, active.Layer.Intensity));
        }
    }

    /// <summary>
    /// Применяет переопределения ко всем работающим слоям и запоминает их для отложенных.
    /// </summary>
    public void UpdateRuntime(ActiveParticleOrchestra? instance, ParticleRuntimeOverrides runtimeOverrides)
    {
        if (instance == null || instance.IsStopped)
            return;

        instance.Context.RuntimeOverrides ??= new ParticleRuntimeOverrides();
        instance.Context.RuntimeOverrides.Merge(runtimeOverrides);
        foreach (var active in instance.Emitters)
            ParticleSystem.UpdateRuntime(active.Emitter, runtimeOverrides);

        if ((runtimeOverrides.Duration != null || runtimeOverrides.EmissionRate != null) &&
            ProtoMan.TryIndex(instance.Orchestra, out var orchestra))
        {
            UpdateManaged(instance, orchestra);
        }
    }

    /// <summary>
    /// Сдвигает общее смещение оркестра; собственные смещения и точки привязки слоёв сохраняются.
    /// </summary>
    public void UpdateSpawnOffset(ActiveParticleOrchestra? instance, Vector2 spawnOffset)
    {
        if (instance == null || instance.IsStopped)
            return;

        instance.Context.SpawnOffset = spawnOffset;
        foreach (var active in instance.Emitters)
            UpdateEmitterOffset(active, instance.Context);
    }

    /// <summary>
    /// Направляет все слои оркестра на точку в мировых координатах.
    /// </summary>
    public void UpdateTargetPosition(ActiveParticleOrchestra? instance, Vector2 targetPosition)
    {
        if (instance == null || instance.IsStopped)
            return;

        instance.Context.TargetPosition = targetPosition;
        foreach (var active in instance.Emitters)
            active.Emitter.TargetPosition = targetPosition;
    }

    private void PruneExpiredPredictedPlays()
    {
        // Отсчитываем историю по состояниям сервера, чтобы пауза в получении пакетов не стирала предсказания.
        var oldestTick = _timing.LastRealTick.Value - _timing.TickRate * PredictionHistorySeconds;
        for (var index = _predictedPlays.Count - 1; index >= 0; index--)
        {
            if (_predictedPlays[index].Tick.Value < oldestTick)
                _predictedPlays.RemoveAt(index);
        }
    }

    // После смены длительности или темпа эмиссии слой может стать постоянным или конечным.
    private void UpdateManaged(ActiveParticleOrchestra instance, ParticleOrchestraPrototype orchestra)
    {
        foreach (var layer in orchestra.Layers)
        {
            if (!IsRestorable(layer, instance.Context))
                continue;

            if (!_managed.Contains(instance))
                _managed.Add(instance);

            return;
        }

        _managed.Remove(instance);
    }

    // Если для постоянного слоя не хватило места, повторяем попытку при следующей проверке.
    private void RestoreManaged()
    {
        for (var index = _managed.Count - 1; index >= 0; index--)
        {
            var instance = _managed[index];
            if (instance.Context.Source is { } source && Deleted(source) ||
                !ProtoMan.TryIndex(instance.Orchestra, out var orchestra))
            {
                Stop(instance);
                continue;
            }

            for (var emitterIndex = instance.Emitters.Count - 1; emitterIndex >= 0; emitterIndex--)
            {
                if (instance.Emitters[emitterIndex].Emitter.Exhausted)
                    instance.Emitters.RemoveAt(emitterIndex);
            }

            var persistent = false;
            foreach (var layer in orchestra.Layers)
            {
                if (!IsRestorable(layer, instance.Context))
                    continue;

                persistent = true;
                if (!HasLayer(instance, layer))
                    SpawnLayer(layer, instance);
            }

            if (!persistent)
                _managed.RemoveAt(index);
        }
    }

    // Слой с AllowedFacings проверяется только при запуске, поэтому заново не создаётся.
    private bool IsRestorable(ParticleOrchestraLayerData layer, ActiveParticleOrchestraContext context)
    {
        return layer.AllowedFacings == null && _particles.IsPersistentEffect(layer.Effect, context.RuntimeOverrides);
    }

    private bool HasLayer(ActiveParticleOrchestra instance, ParticleOrchestraLayerData layer)
    {
        foreach (var active in instance.Emitters)
        {
            if (ReferenceEquals(active.Layer, layer))
                return true;
        }

        foreach (var pending in _pendingLayers)
        {
            if (ReferenceEquals(pending.Instance, instance) && ReferenceEquals(pending.Layer, layer))
                return true;
        }

        return false;
    }

    private static void StopEmitters(ActiveParticleOrchestra instance)
    {
        foreach (var active in instance.Emitters)
            ParticleSystem.StopEffect(active.Emitter);

        instance.Emitters.Clear();
    }

    private bool CanSpawnLayer(ParticleOrchestraLayerData layer, ActiveParticleOrchestraContext context)
    {
        if (layer.AllowedFacings == null)
            return true;

        return context.Source is { } source &&
               !TerminatingOrDeleted(source) &&
               layer.AllowedFacings.Contains(_anchors.GetFacingDirection(source));
    }

    private void SpawnLayer(ParticleOrchestraLayerData layer, ActiveParticleOrchestra instance)
    {
        var context = instance.Context;
        if (instance.IsStopped || !CanSpawnLayer(layer, context))
            return;

        var intensity = context.Intensity * Math.Max(0f, layer.Intensity);
        if (intensity < MinimumIntensity)
            return;

        var sourceColor = ResolveColorSource(layer.ColorSource, context.Source, context.Target) ?? layer.FallbackColor;
        var layerColor = ResolveColorOverride(layer.ColorOverride, sourceColor);
        var colorOverride = ResolveColorOverride(layerColor, context.ColorOverride);
        var overrides = CreateRuntimeOverrides(layer, context);
        var spawnOffset = GetLayerOffset(layer, context, ref overrides, out var source);
        var coordinates = source is { } entity && (layer.Attach || layer.Anchor != null)
            ? TransformSystem.GetMapCoordinates(entity)
            : context.Coordinates;

        var emitter = _particles.SpawnEffect(
            layer.Effect,
            coordinates,
            layer.Attach ? source : null,
            colorOverride,
            overrides,
            context.Movement.LengthSquared() > ParticleSystem.MinDirectionLengthSquared ? context.Movement : null,
            intensity,
            spawnOffset,
            layer.Attach ? layer.Anchor : null,
            layer.LateralOffset,
            layer.MinimumQuality,
            context.TargetPosition);

        if (emitter == null)
            return;

        instance.Emitters.Add(new ActiveParticleOrchestraEmitter(emitter, layer));
    }

    private ParticleRuntimeOverrides? CreateRuntimeOverrides(
        ParticleOrchestraLayerData layer,
        ActiveParticleOrchestraContext context)
    {
        var direction = ResolveDirection(layer.Direction, context);
        var hasDirection = direction.LengthSquared() > ParticleSystem.MinDirectionLengthSquared;
        if (!hasDirection && layer.SpreadAngle == null)
        {
            return context.RuntimeOverrides == null
                ? null
                : new ParticleRuntimeOverrides(context.RuntimeOverrides);
        }

        var overrides = context.RuntimeOverrides == null
            ? new ParticleRuntimeOverrides()
            : new ParticleRuntimeOverrides(context.RuntimeOverrides);
        if (hasDirection)
            overrides.EmitAngle = _anchors.GetEmitAngle(direction);
        if (layer.SpreadAngle is { } spreadAngle)
            overrides.SpreadAngle = spreadAngle;
        return overrides;
    }

    private void UpdateEmitterOffset(
        ActiveParticleOrchestraEmitter active,
        ActiveParticleOrchestraContext context)
    {
        var emitter = active.Emitter;
        emitter.AdditionalSpawnOffset = GetLayerOffset(active.Layer, context, ref emitter.Overrides, out var source);
        if (emitter.VisualAnchor.HasValue)
            _particles.UpdateVisualAnchor(emitter, source);
    }

    // Здесь складываются только смещения слоя и оркестра. Смещение эффекта и подвижный якорь учитывает эмиттер.
    private Vector2 GetLayerOffset(
        ParticleOrchestraLayerData layer,
        ActiveParticleOrchestraContext context,
        ref ParticleRuntimeOverrides? overrides,
        out EntityUid? source)
    {
        var offset = context.SpawnOffset + layer.Offset;
        source = null;
        if (context.Source is not { } entity || TerminatingOrDeleted(entity))
        {
            return layer.Anchor is { } fallbackAnchor
                ? offset + _anchors.GetFallbackOffset(fallbackAnchor, layer.LateralOffset)
                : offset;
        }

        source = entity;
        if (layer.FillSourceSprite &&
            _anchors.TryGetEmissionBox(
                entity,
                Vector2.Zero,
                layer.SourceSpriteCoverage,
                out var boundsOffset,
                out var boundsHalfExtents))
        {
            offset += boundsOffset;
            overrides ??= new ParticleRuntimeOverrides();
            overrides.EmissionShape = ParticleEmissionShapeType.Box;
            overrides.EmissionBoxExtents = boundsHalfExtents;
        }

        return !layer.Attach && layer.Anchor is { } anchor
            ? offset + _anchors.GetOffset(entity, anchor, layer.LateralOffset)
            : offset;
    }

    private Vector2 ResolveDirection(
        ParticleOrchestraDirection direction,
        ActiveParticleOrchestraContext context)
    {
        return direction switch
        {
            ParticleOrchestraDirection.Movement => context.Movement,
            ParticleOrchestraDirection.OppositeMovement => -context.Movement,
            ParticleOrchestraDirection.SourceToPosition => GetDirection(context.Source, context.Coordinates),
            ParticleOrchestraDirection.PositionToSource => -GetDirection(context.Source, context.Coordinates),
            ParticleOrchestraDirection.SourceToTarget => GetDirection(context.Source, context.Target),
            ParticleOrchestraDirection.TargetToSource => GetDirection(context.Target, context.Source),
            ParticleOrchestraDirection.SourceFacing => GetFacingDirection(context.Source),
            _ => Vector2.Zero,
        };
    }

    private Vector2 GetDirection(EntityUid? source, MapCoordinates targetCoordinates)
    {
        if (!TryGetMapCoordinates(source, out var sourceCoordinates))
            return Vector2.Zero;

        if (sourceCoordinates.MapId != targetCoordinates.MapId)
            return Vector2.Zero;

        return targetCoordinates.Position - sourceCoordinates.Position;
    }

    private Vector2 GetDirection(EntityUid? source, EntityUid? target)
    {
        if (!TryGetMapCoordinates(source, out var sourceCoordinates))
            return Vector2.Zero;

        if (!TryGetMapCoordinates(target, out var targetCoordinates))
            return Vector2.Zero;

        if (sourceCoordinates.MapId != targetCoordinates.MapId)
            return Vector2.Zero;

        return targetCoordinates.Position - sourceCoordinates.Position;
    }

    private Vector2 GetFacingDirection(EntityUid? source)
    {
        if (source is not { } sourceEntity || TerminatingOrDeleted(sourceEntity))
            return Vector2.Zero;

        return _anchors.GetFacingWorldDirection(sourceEntity);
    }

    private bool TryGetMapCoordinates(EntityUid? entity, out MapCoordinates coordinates)
    {
        coordinates = default;
        if (entity is not { } uid || TerminatingOrDeleted(uid))
            return false;

        coordinates = TransformSystem.GetMapCoordinates(uid);
        return true;
    }

    private EntityUid? ResolveNetworkEntity(NetEntity? networkEntity)
    {
        if (networkEntity is not { } netEntity)
            return null;

        var entity = GetEntity(netEntity);
        // Сущность вне PVS лежит в nullspace: эффект на ней проиграется не там, где его ждут.
        return entity.IsValid() &&
               !TerminatingOrDeleted(entity) &&
               Transform(entity).MapID != MapId.Nullspace
            ? entity
            : null;
    }

    private bool PlayResolved(
        ParticleOrchestraSpecifier specifier,
        MapCoordinates coordinates,
        EntityUid? source,
        EntityUid? target,
        Vector2 movement)
    {
        var sourceColor = ResolveColorSource(specifier.ColorSource, source, target) ?? specifier.FallbackColor;
        return StartAt(
            specifier.Orchestra,
            coordinates,
            source,
            target,
            movement,
            ResolveColorOverride(specifier.ColorOverride, sourceColor),
            specifier.Intensity,
            spawnOffset: specifier.SpawnOffset) != null;
    }

    private Color? ResolveColorSource(
        ParticleVisualColorSource colorSource,
        EntityUid? source,
        EntityUid? target)
    {
        return colorSource switch
        {
            ParticleVisualColorSource.SourcePointLight => source is { } lightSource &&
                                   !TerminatingOrDeleted(lightSource) &&
                                   TryComp<PointLightComponent>(lightSource, out var light)
                                ? ParticleColorHelper.EnsureVisible(light.Color)
                                : null,
            ParticleVisualColorSource.TargetSpriteDominant => target is { } spriteTarget &&
                                   !TerminatingOrDeleted(spriteTarget) &&
                                   _anchors.TryGetDominantSpriteColor(spriteTarget, out var dominantColor)
                                ? dominantColor
                                : null,
            _ => null,
        };
    }

    private static Color? ResolveColorOverride(Color? layerColor, Color? contextColor)
    {
        if (layerColor is not { } layer)
            return contextColor;

        if (contextColor is not { } context)
            return layer;

        return layer * context;
    }

    private static float NormalizeIntensity(float intensity)
    {
        return float.IsFinite(intensity)
                ? Math.Max(0f, intensity)
                : 0f;
    }

    private readonly record struct PredictedPlay(
        GameTick Tick,
        NetEntity User,
        NetEntity? Source,
        ProtoId<ParticleOrchestraPrototype> Orchestra,
        int PredictionKey);

    private sealed class PendingLayer(
        ParticleOrchestraLayerData layer,
        ActiveParticleOrchestra instance,
        float remaining)
    {
        public readonly ParticleOrchestraLayerData Layer = layer;
        public readonly ActiveParticleOrchestra Instance = instance;
        public float Remaining = remaining;
    }
}
