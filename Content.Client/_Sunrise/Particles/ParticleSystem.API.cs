using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Particles;

// Публичный API: запуск, остановка и настройка эмиттеров из других систем.
public sealed partial class ParticleSystem
{
    internal IReadOnlyList<ActiveEmitter> Emitters => _emitters;

    private static readonly ProtoId<ParticleEffectPrototype> SteamPreviewEffect = "HotSolutionSteam";

    internal ActiveEmitter CreateSteamPreview(MapCoordinates position)
    {
        var emitter = CreateEmitter(_protoManager.Index(SteamPreviewEffect), position, null);
        // Над горячим грилем пар поднимается непрерывно.
        emitter.Overrides = new ParticleRuntimeOverrides { MaxCount = 8, EmissionRate = 7f };
        emitter.PreviewQuality = ParticleQualityLevel.Off;
        return emitter;
    }

    internal void UpdateSteamPreview(ActiveEmitter emitter, float dt)
    {
        if (emitter.Frames.Length > 0)
            TickEmitter(emitter, dt, 0f);
    }

    /// <summary>
    /// Включён ли на текущем качестве слой или эффект с таким LOD-порогом.
    /// </summary>
    public bool IsQualityEnabled(ParticleQualityLevel minimumQuality)
    {
        return _quality >= minimumQuality;
    }

    /// <summary>
    /// Запускает эффект частиц в точке карты с настройками из прототипа.
    /// </summary>
    /// <returns>Эмиттер или <c>null</c>, если эффект не удалось запустить.</returns>
    public ActiveEmitter? SpawnEffect(ProtoId<ParticleEffectPrototype> effectId, MapCoordinates coords)
    {
        return SpawnEffect(effectId, coords, new ParticleSpawnSettings());
    }

    /// <summary>
    /// Запускает эффект частиц в точке карты.
    /// </summary>
    /// <returns>Эмиттер или <c>null</c>, если эффект не удалось запустить.</returns>
    public ActiveEmitter? SpawnEffect(
        ProtoId<ParticleEffectPrototype> effectId,
        MapCoordinates coords,
        in ParticleSpawnSettings settings)
    {
        var depth = settings.SubEmitterDepth;
        if (depth > ParticleOrchestraValidator.MaxSubEmitterDepth)
        {
            if (_rejectedSubEmitters.Add(effectId))
                Log.Error($"Sub-emitter chain is deeper than {ParticleOrchestraValidator.MaxSubEmitterDepth}, dropping '{effectId}'.");

            return null;
        }

        if (!_protoManager.TryIndex(effectId, out var proto))
            return null;

        // Постоянный дочерний эмиттер порождался бы на каждую частицу и никогда не останавливался.
        if (depth > 0 && proto.IsPersistent)
        {
            if (_rejectedSubEmitters.Add(effectId))
                Log.Error($"Persistent particle effect '{effectId}' cannot be used as a sub-emitter, dropping it.");

            return null;
        }

        var priority = proto.Priority;
        var minimumQuality = settings.MinimumQuality > proto.MinimumQuality
            ? settings.MinimumQuality
            : proto.MinimumQuality;

        // Постоянный эмиттер создаётся спящим и проснётся, когда качество повысят.
        if (priority != ParticleEffectPriority.Critical &&
            !IsQualityEnabled(minimumQuality) &&
            !proto.IsPersistentWith(settings.Overrides))
        {
            return null;
        }

        if (_quality == ParticleQualityLevel.Off &&
            priority == ParticleEffectPriority.Critical &&
            CountCriticalEmitters() >= MaxCriticalEmittersWhenOff)
        {
            return null;
        }

        var emitter = CreateEmitter(proto, coords, settings.AttachedEntity);
        if (emitter.Frames.Length == 0)
            return null;

        if (!TryAdmitEmitter(priority))
            return null;

        emitter.ColorOverride = settings.ColorOverride;
        emitter.SubEmitterDepth = depth;
        emitter.Intensity = NormalizeIntensity(settings.Intensity);
        emitter.MinimumQuality = minimumQuality;
        emitter.TargetPosition = settings.TargetPosition;
        emitter.EmitDirection = settings.EmitDirection;
        emitter.AdditionalSpawnOffset = settings.SpawnOffset;

        if (settings.Overrides != null)
            ApplyOverrides(emitter, settings.Overrides);

        if (settings.VisualAnchor.HasValue && settings.AttachedEntity.HasValue)
        {
            emitter.VisualAnchor = settings.VisualAnchor;
            emitter.VisualAnchorLateralOffset = settings.VisualAnchorLateralOffset;
            UpdateVisualAnchor(emitter, settings.AttachedEntity);
        }

        if (settings.InitialVelocity is { } initialVelocity)
        {
            emitter.EmitterVelocity = initialVelocity;
            emitter.PreviousPosition = coords.Position;
            emitter.PreviousMapId = coords.MapId;
            emitter.VelocityInitialized = true;
        }

        // Эмиттер должен быть в списке до всплеска, иначе вытеснение частиц его не увидит.
        _emitters.Add(emitter);

        if (proto.Burst)
        {
            BurstEmit(emitter);
            emitter.Exhausted = true;
        }

        return emitter;
    }

    /// <summary>
    /// Останавливает эмиттер: новые частицы не появляются, уже выпущенные доживают свой срок.
    /// </summary>
    public static void StopEffect(ActiveEmitter? emitter)
    {
        emitter?.Exhausted = true;
    }

    /// <summary>
    /// Применяет к работающему эмиттеру заданные поля <paramref name="overrides"/>; остальные не меняются.
    /// </summary>
    public static void UpdateRuntime(ActiveEmitter emitter, ParticleRuntimeOverrides overrides)
    {
        ApplyOverrides(emitter, overrides);
    }

    /// <summary>
    /// Меняет интенсивность работающего эмиттера. Уже выпущенные частицы сохраняют размер, полученный при появлении.
    /// </summary>
    public static void UpdateIntensity(ActiveEmitter emitter, float intensity)
    {
        emitter.Intensity = NormalizeIntensity(intensity);
    }

    /// <summary>
    /// Уничтожает все эмиттеры и частицы и отменяет отложенные запуски и восстановление оркестров.
    /// </summary>
    /// <returns>Число уничтоженных эмиттеров.</returns>
    public int KillAll()
    {
        var count = _emitters.Count;

        // Владельцы эмиттеров могут продолжать хранить ссылки после очистки.
        foreach (var emitter in _emitters)
            emitter.Exhausted = true;

        ReleaseAllEmitters();
        _pendingSubEmitters.Clear();
        _liveParticleCount = 0;

        var ev = new ParticlePanicEvent();
        RaiseLocalEvent(ref ev);
        return count;
    }

    /// <summary>
    /// Проверяет постоянство эмиттера с учётом переопределённых длительности и темпа эмиссии.
    /// </summary>
    public bool IsPersistentEffect(ProtoId<ParticleEffectPrototype> effectId, ParticleRuntimeOverrides? overrides = null)
    {
        return _protoManager.TryIndex(effectId, out var proto) && proto.IsPersistentWith(overrides);
    }

    internal void UpdateVisualAnchor(ActiveEmitter emitter, EntityUid? source)
    {
        emitter.AnchorOffset = source is { } entity && emitter.VisualAnchor is { } anchor
            ? _anchors.GetOffset(entity, anchor, emitter.VisualAnchorLateralOffset)
            : Vector2.Zero;
    }

    private int CountCriticalEmitters()
    {
        var count = 0;
        foreach (var emitter in _emitters)
        {
            if (emitter.Proto.Priority == ParticleEffectPriority.Critical)
                count++;
        }

        return count;
    }

    private static void ApplyOverrides(ActiveEmitter emitter, ParticleRuntimeOverrides source)
    {
        emitter.Overrides ??= new ParticleRuntimeOverrides();
        emitter.Overrides.Merge(source);

        if (source.EmitAngle is { } emitAngle && emitter.TargetPosition == null)
            emitter.EffectiveEmitAngle = (float)emitAngle.Theta;
    }
}
