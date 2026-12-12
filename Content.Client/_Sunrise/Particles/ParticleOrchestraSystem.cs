using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Events;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Player;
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
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float MinimumIntensity = 0.01f;
    private const int MaxPendingLayers = 512;

    /// <summary>Как часто проверяются потерянные эмиттеры управляемых оркестров, в секундах.</summary>
    private const float RestoreInterval = 1f;

    /// <summary>Сколько ждать серверную копию предсказанного оркестра, прежде чем перестать её ожидать.</summary>
    private static readonly TimeSpan PredictedPlayLifetime = TimeSpan.FromSeconds(2);

    private readonly List<PendingLayer> _pendingLayers = [];

    // Оркестры, уже проигранные предсказанием: серверная копия каждого из них пропускается один раз.
    private readonly List<(ProtoId<ParticleOrchestraPrototype> Orchestra, TimeSpan Expires)> _predictedPlays = new();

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

    [SubscribeNetworkEvent]
    private void OnPlayOrchestra(PlayParticleOrchestraEvent args)
    {
        if (args.PredictedBy is { } predictedBy &&
            GetEntity(predictedBy) == _player.LocalEntity &&
            TryConsumePredictedPlay(args.Orchestra))
        {
            return;
        }

        PlayResolved(
            args.Orchestra,
            args.Coordinates,
            ResolveNetworkEntity(args.Source),
            ResolveNetworkEntity(args.Target),
            args.Movement,
            args.ColorOverride,
            args.Intensity,
            args.ColorSource,
            args.FallbackColor,
            args.SpawnOffset);
    }

    // Слои и эффекты могли измениться: эмиттеры создаются заново при ближайшей проверке.
    protected override void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        base.OnPrototypesReloaded(args);

        if (!args.WasModified<ParticleOrchestraPrototype>() && !args.WasModified<ParticleEffectPrototype>())
            return;

        for (var index = _managed.Count - 1; index >= 0; index--)
        {
            var instance = _managed[index];
            if (!_proto.HasIndex(instance.Orchestra))
            {
                Stop(instance);
                continue;
            }

            StopEmitters(instance);
        }

        _restoreAccumulator = RestoreInterval;
    }

    public override void PlayPredicted(
        ProtoId<ParticleOrchestraPrototype> orchestra,
        EntityUid source,
        EntityUid? user,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        MapCoordinates? coordinates = null,
        ParticleVisualColorSource colorSource = ParticleVisualColorSource.None,
        Color? fallbackColor = null,
        Vector2 spawnOffset = default)
    {
        // Повторы предсказания не должны дублировать эффект.
        if (user == null || user != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        EntityUid? sourceEntity = TerminatingOrDeleted(source) ? null : source;
        MapCoordinates resolved;
        if (coordinates is { } exact)
            resolved = exact;
        else if (sourceEntity is { } existing)
            resolved = _transform.GetMapCoordinates(existing);
        else
            return;

        if (!PlayResolved(
                orchestra,
                resolved,
                sourceEntity,
                target,
                movement,
                colorOverride,
                intensity,
                colorSource,
                fallbackColor,
                spawnOffset))
        {
            return;
        }

        _predictedPlays.Add((orchestra, _timing.RealTime + PredictedPlayLifetime));
    }

    private bool TryConsumePredictedPlay(ProtoId<ParticleOrchestraPrototype> orchestra)
    {
        for (var index = 0; index < _predictedPlays.Count; index++)
        {
            if (_predictedPlays[index].Orchestra != orchestra)
                continue;

            _predictedPlays.RemoveAt(index);
            return true;
        }

        return false;
    }

    private void PruneExpiredPredictedPlays()
    {
        var now = _timing.RealTime;
        for (var index = _predictedPlays.Count - 1; index >= 0; index--)
        {
            if (_predictedPlays[index].Expires <= now)
                _predictedPlays.RemoveAt(index);
        }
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
            _transform.GetMapCoordinates(source),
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
            _transform.GetMapCoordinates(source),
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
        if (!_proto.TryIndex(orchestraId, out var orchestra))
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
        foreach (var layer in orchestra.Layers)
        {
            persistent |= IsRestorable(layer);

            if (layer.Delay <= TimeSpan.Zero)
                SpawnLayer(layer, instance);
            else if (_pendingLayers.Count < MaxPendingLayers)
                _pendingLayers.Add(new PendingLayer(layer, instance, (float)layer.Delay.TotalSeconds));
        }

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

    // Эмиттер постоянного слоя может не создаться из-за предела эмиттеров или пропасть после particlepanic.
    private void RestoreManaged()
    {
        for (var index = _managed.Count - 1; index >= 0; index--)
        {
            var instance = _managed[index];
            if (instance.Context.Source is { } source && Deleted(source) ||
                !_proto.TryIndex(instance.Orchestra, out var orchestra))
            {
                Stop(instance);
                continue;
            }

            for (var emitterIndex = instance.Emitters.Count - 1; emitterIndex >= 0; emitterIndex--)
            {
                if (instance.Emitters[emitterIndex].Emitter.Exhausted)
                    instance.Emitters.RemoveAt(emitterIndex);
            }

            foreach (var layer in orchestra.Layers)
            {
                if (IsRestorable(layer) && !HasLayer(instance, layer))
                    SpawnLayer(layer, instance);
            }
        }
    }

    // Слой с AllowedFacings проверяется только при запуске, поэтому заново не создаётся.
    private bool IsRestorable(ParticleOrchestraLayerData layer)
    {
        return layer.AllowedFacings == null && _particles.IsPersistentEffect(layer.Effect);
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
        // Постоянный слой создаётся и при низком качестве: его эмиттер спит, пока качество не повысят.
        if (!_particles.IsQualityEnabled(layer.MinimumQuality) && !_particles.IsPersistentEffect(layer.Effect))
            return false;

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
        var spawnOffset = context.SpawnOffset + layer.Offset;
        EntityUid? source = context.Source is { } contextSource && !TerminatingOrDeleted(contextSource)
            ? contextSource
            : null;

        if (layer.FillSourceSprite &&
            source is { } boundsSource &&
            _anchors.TryGetEmissionBox(
                boundsSource,
                Vector2.Zero,
                layer.SourceSpriteCoverage,
                out var boundsOffset,
                out var boundsHalfExtents))
        {
            overrides ??= new ParticleRuntimeOverrides();
            overrides.EmissionShape = ParticleEmissionShapeType.Box;
            overrides.EmissionBoxExtents = boundsHalfExtents;
            spawnOffset += boundsOffset;
        }

        var coordinates = context.Coordinates;
        EntityUid? attached = null;
        ParticleVisualAnchor? attachedAnchor = null;

        if (source is not { } sourceEntity)
        {
            if (layer.Anchor is { } fallbackAnchor)
                spawnOffset += _anchors.GetFallbackOffset(fallbackAnchor, layer.LateralOffset);
        }
        else if (layer.Attach)
        {
            coordinates = _transform.GetMapCoordinates(sourceEntity);
            attached = sourceEntity;
            // Привязанная точка пересчитывается каждый кадр самим эмиттером.
            attachedAnchor = layer.Anchor;
        }
        else if (layer.Anchor is { } detachedAnchor)
        {
            coordinates = _transform.GetMapCoordinates(sourceEntity);
            spawnOffset += _anchors.GetOffset(sourceEntity, detachedAnchor, layer.LateralOffset);
        }

        var emitter = _particles.SpawnEffect(
            layer.Effect,
            coordinates,
            attached,
            colorOverride,
            overrides,
            context.Movement.LengthSquared() > 0.0001f ? context.Movement : null,
            intensity,
            spawnOffset,
            attachedAnchor,
            layer.LateralOffset,
            layer.MinimumQuality);

        if (emitter == null)
            return;

        emitter.TargetPosition = context.TargetPosition;
        instance.Emitters.Add(new ActiveParticleOrchestraEmitter(emitter, layer));
    }

    private ParticleRuntimeOverrides? CreateRuntimeOverrides(
        ParticleOrchestraLayerData layer,
        ActiveParticleOrchestraContext context)
    {
        var direction = ResolveDirection(layer.Direction, context);
        if (direction.LengthSquared() <= 0.0001f && layer.SpreadAngle == null)
        {
            return context.RuntimeOverrides == null
                ? null
                : new ParticleRuntimeOverrides(context.RuntimeOverrides);
        }

        var overrides = context.RuntimeOverrides == null
            ? new ParticleRuntimeOverrides()
            : new ParticleRuntimeOverrides(context.RuntimeOverrides);
        if (direction.LengthSquared() > 0.0001f)
            overrides.EmitAngle = _anchors.GetEmitAngle(direction);
        if (layer.SpreadAngle is { } spreadAngle)
            overrides.SpreadAngle = spreadAngle;
        return overrides;
    }

    private void UpdateEmitterOffset(
        ActiveParticleOrchestraEmitter active,
        ActiveParticleOrchestraContext context)
    {
        var layer = active.Layer;
        var emitter = active.Emitter;
        // Смещение из прототипа эффекта складывается со смещениями оркестра так же, как при запуске.
        var baseOffset = emitter.Proto.SpawnOffset + context.SpawnOffset + layer.Offset;

        if (context.Source is not { } source || TerminatingOrDeleted(source))
        {
            emitter.SpawnOffset = layer.Anchor is { } fallbackAnchor
                ? baseOffset + _anchors.GetFallbackOffset(fallbackAnchor, layer.LateralOffset)
                : baseOffset;
            return;
        }

        if (layer.FillSourceSprite &&
            _anchors.TryGetEmissionBox(
                source,
                Vector2.Zero,
                layer.SourceSpriteCoverage,
                out var boundsOffset,
                out var boundsHalfExtents))
        {
            baseOffset += boundsOffset;
            emitter.Overrides ??= new ParticleRuntimeOverrides();
            emitter.Overrides.EmissionShape = ParticleEmissionShapeType.Box;
            emitter.Overrides.EmissionBoxExtents = boundsHalfExtents;
        }

        if (layer.Anchor is { } anchor && layer.Attach)
        {
            emitter.VisualAnchorOffset = baseOffset;
            emitter.SpawnOffset = _anchors.GetOffset(source, anchor, layer.LateralOffset) + baseOffset;
            return;
        }

        emitter.SpawnOffset = layer.Anchor is { } detachedAnchor
            ? baseOffset + _anchors.GetOffset(source, detachedAnchor, layer.LateralOffset)
            : baseOffset;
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

        coordinates = _transform.GetMapCoordinates(uid);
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
        ProtoId<ParticleOrchestraPrototype> orchestra,
        MapCoordinates coordinates,
        EntityUid? source,
        EntityUid? target,
        Vector2 movement,
        Color? colorOverride,
        float intensity,
        ParticleVisualColorSource colorSource,
        Color? fallbackColor,
        Vector2 spawnOffset)
    {
        if (!CanPlayOneShot(orchestra))
            return false;

        var sourceColor = ResolveColorSource(colorSource, source, target) ?? fallbackColor;
        return StartAt(
            orchestra,
            coordinates,
            source,
            target,
            movement,
            ResolveColorOverride(colorOverride, sourceColor),
            intensity,
            spawnOffset: spawnOffset) != null;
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

        return new Color(
            layer.R * context.R,
            layer.G * context.G,
            layer.B * context.B,
            layer.A * context.A);
    }

    private static float NormalizeIntensity(float intensity)
    {
        return float.IsFinite(intensity)
                ? Math.Max(0f, intensity)
                : 0f;
    }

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
