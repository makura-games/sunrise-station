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

    /// <summary>
    /// Включён ли на текущем качестве слой или эффект с таким LOD-порогом.
    /// </summary>
    public bool IsQualityEnabled(ParticleQualityLevel minimumQuality)
    {
        return _quality >= minimumQuality;
    }

    /// <summary>
    /// Запускает эффект частиц в точке карты.
    /// </summary>
    /// <param name="effectId">Прототип эффекта.</param>
    /// <param name="coords">Позиция эмиттера.</param>
    /// <param name="attachedEntity">Сущность, за которой эмиттер будет следовать.</param>
    /// <param name="colorOverride">Оттенок, умножаемый на цвет частиц.</param>
    /// <param name="overrides">Переопределения полей прототипа, применяются до первого всплеска.</param>
    /// <param name="initialVelocity">
    /// Начальная скорость эмиттера. Нужна всплескам с <see cref="ParticleEffectPrototype.InheritVelocity"/>:
    /// они выпускают частицы до первого кадра, когда скорость ещё не измерена.
    /// </param>
    /// <param name="intensity">Множитель темпа эмиссии, размера и предела числа частиц.</param>
    /// <param name="spawnOffset">
    /// Смещение точки появления частиц в мировых координатах, добавляется к смещению из прототипа.
    /// </param>
    /// <param name="visualAnchor">Точка привязки на спрайте <paramref name="attachedEntity"/>.</param>
    /// <param name="visualAnchorLateralOffset">Боковое смещение точки привязки в координатах спрайта.</param>
    /// <param name="minimumQuality">Дополнительный LOD-порог поверх порога эффекта.</param>
    /// <param name="targetPosition">Цель в мировых координатах, учитывается уже при первом всплеске.</param>
    /// <returns>Эмиттер или <c>null</c>, если эффект не удалось запустить.</returns>
    public ActiveEmitter? SpawnEffect(
        ProtoId<ParticleEffectPrototype> effectId,
        MapCoordinates coords,
        EntityUid? attachedEntity = null,
        Color? colorOverride = null,
        ParticleRuntimeOverrides? overrides = null,
        Vector2? initialVelocity = null,
        float intensity = 1f,
        Vector2? spawnOffset = null,
        ParticleVisualAnchor? visualAnchor = null,
        float visualAnchorLateralOffset = 0f,
        ParticleQualityLevel minimumQuality = ParticleQualityLevel.Off,
        Vector2? targetPosition = null)
    {
        return SpawnEffect(
            effectId,
            coords,
            depth: 0,
            attachedEntity,
            colorOverride,
            overrides,
            initialVelocity,
            intensity,
            spawnOffset,
            visualAnchor,
            visualAnchorLateralOffset,
            minimumQuality,
            targetPosition);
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
        return _protoManager.TryIndex(effectId, out var proto) && IsPersistentEmitter(proto, overrides);
    }

    private ActiveEmitter? SpawnEffect(
        ProtoId<ParticleEffectPrototype> effectId,
        MapCoordinates coords,
        int depth,
        EntityUid? attachedEntity = null,
        Color? colorOverride = null,
        ParticleRuntimeOverrides? overrides = null,
        Vector2? initialVelocity = null,
        float intensity = 1f,
        Vector2? spawnOffset = null,
        ParticleVisualAnchor? visualAnchor = null,
        float visualAnchorLateralOffset = 0f,
        ParticleQualityLevel minimumQuality = ParticleQualityLevel.Off,
        Vector2? targetPosition = null)
    {
        if (depth > MaxSubEmitterDepth)
        {
            Log.Warning($"Sub-emitter depth exceeded {MaxSubEmitterDepth}, dropping '{effectId}'.");
            return null;
        }

        if (!_protoManager.TryIndex(effectId, out var proto))
            return null;

        // Постоянный дочерний эмиттер порождался бы на каждую частицу и никогда не останавливался.
        if (depth > 0 && proto.IsPersistent)
        {
            if (_persistentSubEmitterWarnings.Add(effectId))
                Log.Error($"Persistent particle effect '{effectId}' cannot be used as a sub-emitter, dropping it.");

            return null;
        }

        var priority = proto.Priority;
        if (minimumQuality < proto.MinimumQuality)
            minimumQuality = proto.MinimumQuality;

        // Постоянный эмиттер создаётся спящим и проснётся, когда качество повысят.
        if (priority != ParticleEffectPriority.Critical &&
            !IsQualityEnabled(minimumQuality) &&
            !IsPersistentEmitter(proto, overrides))
        {
            return null;
        }

        if (_quality == ParticleQualityLevel.Off &&
            priority == ParticleEffectPriority.Critical &&
            CountCriticalEmitters() >= MaxCriticalEmittersWhenOff)
        {
            return null;
        }

        var emitter = CreateEmitter(proto, coords, attachedEntity);
        if (emitter.Frames.Length == 0)
            return null;

        if (!TryAdmitEmitter(priority))
            return null;

        emitter.ColorOverride = colorOverride;
        emitter.SubEmitterDepth = depth;
        emitter.Intensity = NormalizeIntensity(intensity);
        emitter.MinimumQuality = minimumQuality;
        emitter.TargetPosition = targetPosition;
        emitter.AdditionalSpawnOffset = spawnOffset ?? Vector2.Zero;

        if (overrides != null)
            ApplyOverrides(emitter, overrides);

        if (visualAnchor.HasValue && attachedEntity.HasValue)
        {
            emitter.VisualAnchor = visualAnchor;
            emitter.VisualAnchorLateralOffset = visualAnchorLateralOffset;
            UpdateVisualAnchor(emitter, attachedEntity);
        }

        if (initialVelocity.HasValue)
        {
            emitter.EmitterVelocity = initialVelocity.Value;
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
