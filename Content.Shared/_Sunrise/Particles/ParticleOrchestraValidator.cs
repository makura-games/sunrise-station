using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Проверяет, что эффекты частиц завершаются без внешней остановки.
/// </summary>
public static class ParticleOrchestraValidator
{
    /// <summary>
    /// Проверяет, что оркестр и все его дочерние эмиттеры завершаются без внешней остановки.
    /// </summary>
    public static bool TryValidateOneShot(
        IPrototypeManager prototype,
        ProtoId<ParticleOrchestraPrototype> orchestraId,
        out string? error)
    {
        if (!prototype.TryIndex(orchestraId, out var orchestra))
        {
            error = $"unknown orchestra '{orchestraId}'";
            return false;
        }

        var path = new HashSet<ProtoId<ParticleEffectPrototype>>();
        var validated = new HashSet<ProtoId<ParticleEffectPrototype>>();
        foreach (var layer in orchestra.Layers)
        {
            if (!TryValidateFinite(prototype, layer.Effect, path, validated, out error))
                return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Проверяет, что цепочка дочерних эмиттеров эффекта конечна. Сам эффект может быть постоянным,
    /// но дочерний постоянный эмиттер порождался бы на каждую частицу и никогда не останавливался.
    /// </summary>
    public static bool TryValidateSubEmitters(
        IPrototypeManager prototype,
        ProtoId<ParticleEffectPrototype> effectId,
        out string? error)
    {
        if (!prototype.TryIndex(effectId, out var effect))
        {
            error = $"unknown particle effect '{effectId}'";
            return false;
        }

        var path = new HashSet<ProtoId<ParticleEffectPrototype>> { effectId };
        var validated = new HashSet<ProtoId<ParticleEffectPrototype>>();
        return TryValidateChildren(prototype, effect, path, validated, out error);
    }

    private static bool TryValidateFinite(
        IPrototypeManager prototype,
        ProtoId<ParticleEffectPrototype> effectId,
        HashSet<ProtoId<ParticleEffectPrototype>> path,
        HashSet<ProtoId<ParticleEffectPrototype>> validated,
        out string? error)
    {
        if (validated.Contains(effectId))
        {
            error = null;
            return true;
        }

        if (!prototype.TryIndex(effectId, out var effect))
        {
            error = $"unknown particle effect '{effectId}'";
            return false;
        }

        if (!path.Add(effectId))
        {
            error = $"cyclic sub-emitter chain at '{effectId}'";
            return false;
        }

        bool valid;
        if (effect.IsPersistent)
        {
            error = $"persistent particle effect '{effectId}' requires an explicit stop lifecycle";
            valid = false;
        }
        else
        {
            valid = TryValidateChildren(prototype, effect, path, validated, out error);
        }

        path.Remove(effectId);
        if (valid)
            validated.Add(effectId);

        return valid;
    }

    private static bool TryValidateChildren(
        IPrototypeManager prototype,
        ParticleEffectPrototype effect,
        HashSet<ProtoId<ParticleEffectPrototype>> path,
        HashSet<ProtoId<ParticleEffectPrototype>> validated,
        out string? error)
    {
        if (effect.SubEmitterOnSpawn is { } spawnEffect &&
            !TryValidateFinite(prototype, spawnEffect, path, validated, out error))
        {
            return false;
        }

        if (effect.SubEmitterOnDeath is { } deathEffect &&
            !TryValidateFinite(prototype, deathEffect, path, validated, out error))
        {
            return false;
        }

        error = null;
        return true;
    }
}
