using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Particles;

// Ограничение нагрузки, переиспользование частиц и очистка эмиттеров.
public sealed partial class ParticleSystem
{
    private int GetGlobalBudget(ParticleEffectPrototype proto)
    {
        var fraction = proto.Priority switch
        {
            ParticleEffectPriority.Critical => 1f,
            ParticleEffectPriority.Decorative => DecorativeBudgetFraction,
            ParticleEffectPriority.Ambient => AmbientBudgetFraction,
            ParticleEffectPriority.Interaction => InteractionBudgetFraction,
            _ => 1f,
        };

        return proto.Priority == ParticleEffectPriority.Critical
            ? Math.Max(_globalBudget, CriticalMinimumBudget)
            : (int)MathF.Floor(_globalBudget * fraction);
    }

    private static bool AllBurstsFired(ActiveEmitter emitter)
    {
        foreach (var fired in emitter.FiredBursts)
        {
            if (!fired)
                return false;
        }

        return true;
    }

    private int GetScaledMaxCount(
        ParticleEffectPrototype proto,
        int maxCount,
        float qualityMultiplier,
        float intensity)
    {
        var scaled = Math.Min(
            Math.Max(0, maxCount) * (double)qualityMultiplier * intensity,
            HardMaxParticles);
        var result = (int)Math.Ceiling(scaled);

        return proto.Priority == ParticleEffectPriority.Critical &&
               _quality < ParticleQualityLevel.High
            ? Math.Min(result, CriticalMaxParticles)
            : result;
    }

    private float GetQualityMultiplier(ActiveEmitter emitter)
    {
        if (emitter.Proto.Priority == ParticleEffectPriority.Critical)
            return 1f;

        return IsQualityEnabled(emitter.MinimumQuality)
            ? QualityMultipliers[(int)_quality]
            : 0f;
    }

    private bool TryEmitParticle(ActiveEmitter emitter, float eyeAngle, int globalBudget)
    {
        // При нулевом бюджете вытеснение освободило бы место, которого у приоритета нет вовсе.
        if (globalBudget <= 0 ||
            _liveParticleCount >= globalBudget && !TryEvictLowerPriorityParticle(emitter.Proto.Priority))
            return false;

        EmitParticle(emitter, eyeAngle);
        return true;
    }

    private bool TryEvictLowerPriorityParticle(ParticleEffectPriority requestedPriority)
    {
        if (requestedPriority == ParticleEffectPriority.Decorative)
            return false;

        var selectedEmitter = -1;
        var selectedPriority = requestedPriority;
        for (var emitterIndex = 0; emitterIndex < _emitters.Count; emitterIndex++)
        {
            var emitter = _emitters[emitterIndex];
            if (emitter.Particles.Count == 0)
                continue;

            var priority = emitter.Proto.Priority;
            if (priority >= selectedPriority)
                continue;

            selectedPriority = priority;
            selectedEmitter = emitterIndex;
            if (priority == ParticleEffectPriority.Decorative)
                break;
        }

        if (selectedEmitter < 0)
            return false;

        var selected = _emitters[selectedEmitter];
        ReleaseParticleAt(selected, selected.Particles.Count - 1);
        return true;
    }

    private bool TryAdmitEmitter(ParticleEffectPriority requestedPriority)
    {
        // Оставляем место для критичных эффектов и при смене качества с высокого на Off.
        // Уже работающие критичные эмиттеры занимают свою часть резерва.
        const int cosmeticLimit = HardMaxEmitters - MaxCriticalEmittersWhenOff;
        var reserveForCritical = requestedPriority != ParticleEffectPriority.Critical &&
                                 _emitters.Count >= cosmeticLimit &&
                                 _emitters.Count - CountCriticalEmitters() >= cosmeticLimit;
        if (_emitters.Count < HardMaxEmitters && !reserveForCritical)
            return true;

        for (var emitterIndex = 0; emitterIndex < _emitters.Count; emitterIndex++)
        {
            var emitter = _emitters[emitterIndex];
            if (!emitter.Exhausted || emitter.Particles.Count > 0)
                continue;

            if (reserveForCritical && emitter.Proto.Priority == ParticleEffectPriority.Critical)
                continue;

            RecycleEmitterAt(emitterIndex);
            return true;
        }

        for (var emitterIndex = 0; emitterIndex < _emitters.Count; emitterIndex++)
        {
            var emitter = _emitters[emitterIndex];
            // Другие системы держат ссылки на работающие эмиттеры, поэтому вытеснять можно только завершённые.
            if (!emitter.Exhausted || emitter.Proto.Priority >= requestedPriority)
                continue;

            RecycleEmitterAt(emitterIndex);
            return true;
        }

        return false;
    }

    private void ReleaseParticleAt(ActiveEmitter emitter, int particleIndex)
    {
        var particle = emitter.Particles.RemoveSwap(particleIndex);
        ReturnToPool(particle);
        _liveParticleCount--;
    }

    private void ReleaseEmitterParticles(ActiveEmitter emitter)
    {
        foreach (var particle in emitter.Particles)
            ReturnToPool(particle);

        _liveParticleCount -= emitter.Particles.Count;
        emitter.Particles.Clear();
    }

    private void ReturnToPool(ParticleData particle)
    {
        if (_particlePool.Count < HardMaxParticles)
            _particlePool.Push(particle);
    }

    private void RecycleEmitterAt(int emitterIndex)
    {
        ReleaseEmitterParticles(_emitters[emitterIndex]);
        _emitters.RemoveAt(emitterIndex);
    }

    private void ReleaseAllEmitters()
    {
        for (var emitterIndex = _emitters.Count - 1; emitterIndex >= 0; emitterIndex--)
            RecycleEmitterAt(emitterIndex);
    }

    private static float NormalizeIntensity(float intensity)
    {
        return float.IsFinite(intensity)
                ? Math.Clamp(intensity, 0f, MaxIntensity)
                : 0f;
    }

    private static bool IsPersistentEmitter(ParticleEffectPrototype proto, ParticleRuntimeOverrides? overrides)
    {
        var duration = overrides?.Duration ?? proto.Duration;
        var emissionRate = overrides?.EmissionRate ?? proto.EmissionRate;
        return !proto.Burst && duration <= TimeSpan.Zero && emissionRate > 0f;
    }

    private void KillCosmeticParticles()
    {
        foreach (var emitter in _emitters)
        {
            if (emitter.Proto.Priority == ParticleEffectPriority.Critical)
                continue;

            ReleaseEmitterParticles(emitter);
            emitter.EmitAccum = 0f;
        }
    }
}
