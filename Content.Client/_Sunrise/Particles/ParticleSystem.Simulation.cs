using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Particles;

// Симуляция эмиттеров и отдельных частиц.
public sealed partial class ParticleSystem
{
    private const int MaxAnimationStepsPerFrame = 64;
    private const float NoiseOffsetRange = 100f;

    private void TickEmitter(ActiveEmitter emitter, float dt, float eyeAngle)
    {
        var proto = emitter.Proto;
        UpdateEmitAngle(emitter, eyeAngle);

        var overrides = emitter.Overrides;
        var drag = overrides?.Drag ?? proto.Drag;
        var terminalSpeed = overrides?.TerminalSpeed ?? proto.TerminalSpeed;
        var duration = (float)(overrides?.Duration ?? proto.Duration).TotalSeconds;
        var emissionRate = overrides?.EmissionRate ?? proto.EmissionRate;
        var maxCount = overrides?.MaxCount ?? proto.MaxCount;
        var intensity = NormalizeIntensity(emitter.Intensity);
        emitter.Intensity = intensity;

        var step = new ParticleStep(
            dt,
            drag > 0f ? MathF.Exp(-drag * dt) : 1f,
            overrides?.ConstantForce ?? proto.ConstantForce,
            terminalSpeed,
            overrides?.Gravity ?? proto.Gravity,
            overrides?.NoiseStrength ?? proto.NoiseStrength,
            overrides?.NoiseFrequency ?? proto.NoiseFrequency);

        var previousAge = emitter.Age;
        emitter.Age += dt;
        var finishing = !emitter.Exhausted && duration > 0f && emitter.Age >= duration;

        AdvanceAnimation(emitter, dt);

        for (var particleIndex = emitter.Particles.Count - 1; particleIndex >= 0; particleIndex--)
        {
            var particle = emitter.Particles[particleIndex];
            particle.Age += dt;

            if (particle.Age >= particle.Lifetime)
            {
                if (proto.SubEmitterOnDeath is { } onDeath)
                    QueueSubEmitter(onDeath, particle, emitter, eyeAngle);

                ReleaseParticleAt(emitter, particleIndex);
                continue;
            }

            SimulateParticle(particle, in step, emitter.Compiled);
        }

        if (emitter.Exhausted)
            return;

        var qualityMultiplier = GetQualityMultiplier(emitter);
        var scaledMax = GetScaledMaxCount(proto, maxCount, qualityMultiplier, intensity);
        var globalBudget = GetGlobalBudget(proto);

        var burstTimes = emitter.Compiled.BurstTimes;
        for (var burstIndex = 0; burstIndex < burstTimes.Length; burstIndex++)
        {
            if (emitter.FiredBursts[burstIndex] || emitter.Age < burstTimes[burstIndex])
                continue;

            // Всплеск после конца длительности не срабатывает никогда.
            if (duration > 0f && burstTimes[burstIndex] > duration)
                continue;

            emitter.FiredBursts[burstIndex] = true;
            var burstCount = Math.Max(0, proto.Bursts[burstIndex].Count) * (double)qualityMultiplier * intensity;
            var toEmit = (int)Math.Ceiling(Math.Min(burstCount, scaledMax));
            for (var emitted = 0; emitted < toEmit && emitter.Particles.Count < scaledMax; emitted++)
            {
                if (!TryEmitParticle(emitter, eyeAngle, globalBudget))
                    break;
            }
        }

        if (!proto.Burst)
        {
            // Последний шаг эмитит только до конца длительности, а не весь dt.
            var emitDt = finishing ? Math.Max(0f, duration - previousAge) : dt;
            EmitContinuous(emitter, emitDt, eyeAngle, duration, emissionRate * qualityMultiplier, scaledMax, globalBudget);
        }

        if (finishing)
        {
            emitter.Exhausted = true;
            return;
        }

        // Расписание из одних всплесков без непрерывной эмиссии завершается само.
        if (duration <= 0f && emissionRate <= 0f && AllBurstsFired(emitter))
            emitter.Exhausted = true;
    }

    private void EmitContinuous(
        ActiveEmitter emitter,
        float dt,
        float eyeAngle,
        float duration,
        float emissionRate,
        int scaledMax,
        int globalBudget)
    {
        var canEmit = scaledMax - emitter.Particles.Count;
        if (canEmit <= 0)
            return;

        var emissionMultiplier = 1f;
        if (emitter.Compiled.EmissionOverTime is { } emissionSamples)
        {
            // У бесконечного эмиттера кривая проигрывается за первую секунду.
            var time = duration > 0f ? emitter.Age / duration : emitter.Age;
            emissionMultiplier = CompiledParticleEffect.Sample(emissionSamples, time);
        }

        var emittedThisFrame = emissionRate * emissionMultiplier * dt * emitter.Intensity;
        if (float.IsFinite(emittedThisFrame) && emittedThisFrame > 0f)
            emitter.EmitAccum = Math.Min(emitter.EmitAccum + emittedThisFrame, HardMaxParticles);

        var toEmit = (int)emitter.EmitAccum;
        emitter.EmitAccum -= toEmit;
        toEmit = Math.Min(toEmit, canEmit);

        for (var emitted = 0; emitted < toEmit; emitted++)
        {
            if (!TryEmitParticle(emitter, eyeAngle, globalBudget))
                break;
        }
    }

    private static void UpdateEmitAngle(ActiveEmitter emitter, float eyeAngle)
    {
        if (emitter.TargetPosition is { } target)
        {
            var worldDirection = target - (emitter.MapCoords.Position + emitter.SpawnOffset);
            if (worldDirection.LengthSquared() > MinDirectionLengthSquared)
                emitter.EffectiveEmitAngle = WorldDirectionToEmitAngle(worldDirection, eyeAngle);

            return;
        }

        if (emitter.Overrides?.EmitAngle is { } overriddenAngle)
        {
            emitter.EffectiveEmitAngle = (float)overriddenAngle.Theta;
            return;
        }

        if (emitter.EmitDirection is { } emitDirection)
        {
            emitter.EffectiveEmitAngle = WorldDirectionToEmitAngle(emitDirection, eyeAngle);
            return;
        }

        var velocityDirection = emitter.Proto.DirectionMode switch
        {
            ParticleEmissionDirectionMode.EmitterVelocity => emitter.EmitterVelocity,
            ParticleEmissionDirectionMode.OppositeEmitterVelocity => -emitter.EmitterVelocity,
            _ => Vector2.Zero,
        };

        emitter.EffectiveEmitAngle = velocityDirection.LengthSquared() > MinDirectionLengthSquared
            ? WorldDirectionToEmitAngle(velocityDirection, eyeAngle)
            : (float)emitter.Proto.EmitAngle.Theta;
    }

    // Угол эмиссии отсчитывается от направления «вверх по экрану».
    private static float WorldDirectionToEmitAngle(Vector2 worldDirection, float eyeAngle)
    {
        var screen = WorldToScreen(worldDirection, eyeAngle);
        return MathF.Atan2(screen.X, screen.Y);
    }

    private static Vector2 WorldToScreen(Vector2 world, float eyeAngle)
    {
        var cos = MathF.Cos(eyeAngle);
        var sin = MathF.Sin(eyeAngle);
        return new Vector2(world.X * cos - world.Y * sin, world.X * sin + world.Y * cos);
    }

    private static void AdvanceAnimation(ActiveEmitter emitter, float dt)
    {
        if (emitter.Delays.Length == 0 || emitter.Frames.Length <= 1)
            return;

        emitter.AnimTimer += dt;
        // Почти нулевые задержки иначе крутят цикл тысячи раз за кадр.
        for (var steps = 0; emitter.AnimTimer >= emitter.Delays[emitter.AnimFrame]; steps++)
        {
            var delay = emitter.Delays[emitter.AnimFrame];
            if (delay <= 0f || steps >= MaxAnimationStepsPerFrame)
            {
                emitter.AnimTimer = 0f;
                break;
            }

            emitter.AnimTimer -= delay;
            emitter.AnimFrame = (emitter.AnimFrame + 1) % emitter.Frames.Length;
        }
    }

    private void BurstEmit(ActiveEmitter emitter)
    {
        var proto = emitter.Proto;
        var eyeAngle = (float)_eye.CurrentEye.Rotation;
        UpdateEmitAngle(emitter, eyeAngle);
        var maxCount = emitter.Overrides?.MaxCount ?? proto.MaxCount;
        emitter.Intensity = NormalizeIntensity(emitter.Intensity);

        var count = GetScaledMaxCount(proto, maxCount, GetQualityMultiplier(emitter), emitter.Intensity);
        var globalBudget = GetGlobalBudget(proto);
        for (var emitted = 0; emitted < count; emitted++)
        {
            if (!TryEmitParticle(emitter, eyeAngle, globalBudget))
                break;
        }
    }

    private void EmitParticle(ActiveEmitter emitter, float eyeAngle)
    {
        var proto = emitter.Proto;
        var overrides = emitter.Overrides;

        var particle = _particlePool.TryPop(out var pooled) ? pooled : new ParticleData();
        particle.Reset();
        if (emitter.PreviewQuality == null)
            _liveParticleCount++;

        var lifetime = (float)(overrides?.Lifetime ?? proto.Lifetime).TotalSeconds;
        var lifetimeVariance = (float)(overrides?.LifetimeVariance ?? proto.LifetimeVariance).TotalSeconds;
        var spreadAngle = (float)(overrides?.SpreadAngle?.Theta ?? proto.SpreadAngle.Theta);
        var speedVariance = overrides?.SpeedVariance ?? proto.SpeedVariance;
        var sizeVariance = overrides?.SizeVariance ?? proto.SizeVariance;
        var inheritVelocity = overrides?.InheritVelocity ?? proto.InheritVelocity;
        var startRotation = (float)(overrides?.StartRotation?.Theta ?? proto.StartRotation.Theta);
        var startRotationVariance = (float)(overrides?.StartRotationVariance?.Theta ?? proto.StartRotationVariance.Theta);
        var rotationSpeed = (float)(overrides?.RotationSpeed?.Theta ?? proto.RotationSpeed.Theta);
        var rotationSpeedVariance = (float)(overrides?.RotationSpeedVariance?.Theta ?? proto.RotationSpeedVariance.Theta);

        particle.Lifetime = MathF.Max(MinParticleLifetime, lifetime + _random.NextFloat(-lifetimeVariance, lifetimeVariance));

        var spreadOffset = _random.NextFloat(-spreadAngle * 0.5f, spreadAngle * 0.5f);
        var angle = emitter.EffectiveEmitAngle + spreadOffset;
        var speed = MathF.Max(0f, (overrides?.Speed ?? proto.Speed) + _random.NextFloat(-speedVariance, speedVariance));

        particle.LocalOffset = SampleEmissionShape(
            overrides?.EmissionShape ?? proto.Shape.Type,
            overrides?.EmissionRadius ?? proto.Shape.Radius,
            overrides?.EmissionBoxExtents ?? proto.Shape.BoxExtents,
            overrides?.EmissionLineStart ?? proto.Shape.LineStart,
            overrides?.EmissionLineEnd ?? proto.Shape.LineEnd,
            overrides?.EmissionTriangleLength ?? proto.Shape.TriangleLength,
            overrides?.EmissionTriangleHalfWidth ?? proto.Shape.TriangleHalfWidth,
            emitter.EffectiveEmitAngle);

        var direction = new Vector2(MathF.Sin(angle), MathF.Cos(angle));
        if (proto.DirectionMode is ParticleEmissionDirectionMode.RadialOutward or ParticleEmissionDirectionMode.RadialInward &&
            emitter.TargetPosition == null &&
            overrides?.EmitAngle == null &&
            emitter.EmitDirection == null &&
            particle.LocalOffset.LengthSquared() > MinDirectionLengthSquared)
        {
            // Радиальное направление зависит от точки, выбранной на форме эмиссии.
            var radial = Vector2.Normalize(particle.LocalOffset);
            if (proto.DirectionMode == ParticleEmissionDirectionMode.RadialInward)
                radial = -radial;

            var spreadCos = MathF.Cos(spreadOffset);
            var spreadSin = MathF.Sin(spreadOffset);
            direction = new Vector2(
                radial.X * spreadCos + radial.Y * spreadSin,
                radial.Y * spreadCos - radial.X * spreadSin);
        }

        particle.Velocity = direction * speed;
        if (inheritVelocity != 0f && emitter.EmitterVelocity != Vector2.Zero)
            particle.Velocity += WorldToScreen(emitter.EmitterVelocity * inheritVelocity, eyeAngle);

        if (proto.WorldSpace)
            particle.SpawnOrigin = emitter.MapCoords.Position + emitter.SpawnOffset;

        particle.SpawnSpeed = speed;
        particle.SpawnIntensity = emitter.Intensity;
        particle.SizeMultiplier = sizeVariance > 0f
            ? 1f + _random.NextFloat(-sizeVariance, sizeVariance)
            : 1f;
        particle.Rotation = startRotation + _random.NextFloat(-startRotationVariance, startRotationVariance);
        particle.RotationSpeed = rotationSpeed + _random.NextFloat(-rotationSpeedVariance, rotationSpeedVariance);
        particle.NoiseOffset = _random.NextVector2Box(NoiseOffsetRange, NoiseOffsetRange);

        emitter.Particles.Add(particle);

        if (proto.SubEmitterOnSpawn is { } onSpawn)
            QueueSubEmitter(onSpawn, particle, emitter, eyeAngle);
    }

    private void QueueSubEmitter(
        ProtoId<ParticleEffectPrototype> effect,
        ParticleData particle,
        ActiveEmitter emitter,
        float eyeAngle)
    {
        var position = ComputeParticleWorldPos(particle, emitter, eyeAngle);
        _pendingSubEmitters.Add((effect, new MapCoordinates(position, emitter.MapCoords.MapId), emitter.SubEmitterDepth + 1));
    }

    private static void SimulateParticle(ParticleData particle, in ParticleStep step, CompiledParticleEffect compiled)
    {
        var dt = step.DeltaTime;
        var ageRatio = particle.AgeRatio;

        if (step.DragMultiplier < 1f)
            particle.Velocity *= step.DragMultiplier;

        if (step.ConstantForce != Vector2.Zero)
            particle.Velocity += step.ConstantForce * dt;

        if (compiled.ForceOverLifetime is { } forceSamples)
            particle.Velocity += CompiledParticleEffect.Sample(forceSamples, ageRatio) * dt;

        // Кривая скорости задаёт модуль скорости, направление остаётся прежним.
        if (compiled.SpeedOverLifetime is { } speedSamples)
        {
            var currentSpeed = particle.Velocity.Length();
            if (currentSpeed > 0f)
                particle.Direction = particle.Velocity / currentSpeed;

            var curveSpeed = CompiledParticleEffect.Sample(speedSamples, ageRatio) * particle.SpawnSpeed;
            particle.Velocity = particle.Direction * curveSpeed;
        }

        if (step.TerminalSpeed > 0f)
        {
            var speedSquared = particle.Velocity.LengthSquared();
            if (speedSquared > step.TerminalSpeed * step.TerminalSpeed)
                particle.Velocity *= step.TerminalSpeed / MathF.Sqrt(speedSquared);
        }

        particle.LocalOffset += particle.Velocity * dt;

        // Кривая сдвигает позицию и не меняет саму скорость.
        if (compiled.VelocityOverLifetime is { } velocitySamples)
            particle.LocalOffset += CompiledParticleEffect.Sample(velocitySamples, ageRatio) * dt;

        if (step.Gravity != 0f)
            particle.LocalOffset.Y -= step.Gravity * dt * ageRatio;

        if (step.NoiseStrength > 0f)
        {
            var noiseX = ValueNoise(particle.NoiseOffset.X + particle.Age * step.NoiseFrequency, particle.NoiseOffset.Y);
            var noiseY = ValueNoise(particle.NoiseOffset.X, particle.NoiseOffset.Y + particle.Age * step.NoiseFrequency);
            particle.LocalOffset += new Vector2(noiseX, noiseY) * step.NoiseStrength * dt;
        }

        if (particle.RotationSpeed != 0f)
            particle.Rotation += particle.RotationSpeed * dt;
    }

    private static Vector2 ComputeParticleWorldPos(ParticleData particle, ActiveEmitter emitter, float eyeAngle)
    {
        var origin = emitter.Proto.WorldSpace
            ? particle.SpawnOrigin
            : emitter.MapCoords.Position + emitter.SpawnOffset;
        return origin + WorldToScreen(particle.LocalOffset, -eyeAngle);
    }

    // Вызывается и для эмиттеров вне экрана: иначе они теряют сущность и скорость.
    private void UpdateEmitterTransform(ActiveEmitter emitter, float dt)
    {
        var newPosition = emitter.MapCoords.Position;
        var newMapId = emitter.MapCoords.MapId;
        EntityUid? attachedEntity = null;
        if (emitter.AttachedEntity is { } attached)
        {
            if (Deleted(attached))
            {
                emitter.Exhausted = true;
                emitter.AttachedEntity = null;
            }
            else
            {
                var oldMapId = emitter.MapCoords.MapId;
                emitter.MapCoords = _transform.GetMapCoordinates(attached);
                newPosition = emitter.MapCoords.Position;
                newMapId = emitter.MapCoords.MapId;
                attachedEntity = attached;

                // Мировые координаты частиц со старой карты на новой не имеют смысла.
                if (oldMapId != newMapId && emitter.Proto.WorldSpace)
                    ReleaseEmitterParticles(emitter);

                if (emitter.VisualAnchor.HasValue)
                    UpdateVisualAnchor(emitter, attached);
            }
        }

        emitter.Suppressed = attachedEntity is { } hidden &&
                             emitter.Proto.IsPersistentWith(emitter.Overrides) &&
                             IsHiddenInContainer(hidden);

        // Скорость из физики не дрожит между кадрами, в отличие от разницы позиций.
        if (attachedEntity is { } physicsEntity &&
            _physicsQuery.TryComp(physicsEntity, out var physics))
        {
            emitter.EmitterVelocity = _physics.GetMapLinearVelocity(physicsEntity, physics);
            emitter.PreviousPosition = newPosition;
            emitter.PreviousMapId = newMapId;
            emitter.VelocityInitialized = true;
            return;
        }

        if (!emitter.VelocityInitialized)
        {
            emitter.PreviousPosition = newPosition;
            emitter.PreviousMapId = newMapId;
            emitter.VelocityInitialized = true;
            return;
        }

        if (emitter.PreviousMapId != newMapId)
            emitter.EmitterVelocity = Vector2.Zero;
        else if (dt > 0f)
            emitter.EmitterVelocity = (newPosition - emitter.PreviousPosition) / dt;

        emitter.PreviousPosition = newPosition;
        emitter.PreviousMapId = newMapId;
    }

    private bool IsHiddenInContainer(EntityUid uid)
    {
        if (!_spriteQuery.TryComp(uid, out var sprite) || !sprite.ContainerOccluded)
            return false;

        // Предмет в руке скрыт как сущность, но виден на спрайте владельца.
        if (!_container.TryGetContainingContainer((uid, null, null), out var container) ||
            !_hands.IsHolding(container.Owner, uid))
        {
            return true;
        }

        return _spriteQuery.TryComp(container.Owner, out var holderSprite) && holderSprite.ContainerOccluded;
    }

    /// <summary>
    /// Старит эмиттер, который сейчас не симулируется: вне экрана или спрятан в контейнере.
    /// Новые частицы не появляются, уже выпущенные доживают свой срок без движения.
    /// </summary>
    private void AgeIdleEmitter(ActiveEmitter emitter, float dt)
    {
        emitter.Age += dt;

        var proto = emitter.Proto;
        var duration = (float)(emitter.Overrides?.Duration ?? proto.Duration).TotalSeconds;
        if (!emitter.Exhausted && duration > 0f && emitter.Age >= duration)
            emitter.Exhausted = true;

        var burstTimes = emitter.Compiled.BurstTimes;
        for (var burstIndex = 0; burstIndex < burstTimes.Length; burstIndex++)
        {
            if (emitter.Age >= burstTimes[burstIndex])
                emitter.FiredBursts[burstIndex] = true;
        }

        var emissionRate = emitter.Overrides?.EmissionRate ?? proto.EmissionRate;
        if (!emitter.Exhausted && duration <= 0f && emissionRate <= 0f && AllBurstsFired(emitter))
            emitter.Exhausted = true;

        for (var particleIndex = emitter.Particles.Count - 1; particleIndex >= 0; particleIndex--)
        {
            var particle = emitter.Particles[particleIndex];
            particle.Age += dt;
            if (particle.Age >= particle.Lifetime)
                ReleaseParticleAt(emitter, particleIndex);
        }
    }

    /// <summary>Параметры шага симуляции, общие для всех частиц эмиттера.</summary>
    private readonly record struct ParticleStep(
        float DeltaTime,
        float DragMultiplier,
        Vector2 ConstantForce,
        float TerminalSpeed,
        float Gravity,
        float NoiseStrength,
        float NoiseFrequency);
}
