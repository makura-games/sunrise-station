using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Проверяет, что эффекты частиц завершаются без внешней остановки.
/// </summary>
public static class ParticleOrchestraValidator
{
    /// <summary>Предел вложенности дочерних эмиттеров, у корневого эффекта глубина 0.</summary>
    public const int MaxSubEmitterDepth = 3;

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
        foreach (var layer in orchestra.Layers)
        {
            if (!TryValidateFinite(prototype, layer.Effect, path, out error))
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
        return TryValidateChildren(prototype, effect, path, out error);
    }

    private static bool TryValidateFinite(
        IPrototypeManager prototype,
        ProtoId<ParticleEffectPrototype> effectId,
        HashSet<ProtoId<ParticleEffectPrototype>> path,
        out string? error)
    {
        if (!prototype.TryIndex(effectId, out var effect))
        {
            error = $"unknown particle effect '{effectId}'";
            return false;
        }

        if (path.Contains(effectId))
        {
            error = $"cyclic sub-emitter chain at '{effectId}'";
            return false;
        }

        if (path.Count > MaxSubEmitterDepth)
        {
            error = $"sub-emitter chain at '{effectId}' is deeper than {MaxSubEmitterDepth}";
            return false;
        }

        if (effect.IsPersistent)
        {
            error = $"persistent particle effect '{effectId}' requires an explicit stop lifecycle";
            return false;
        }

        path.Add(effectId);
        var valid = TryValidateChildren(prototype, effect, path, out error);
        path.Remove(effectId);
        return valid;
    }

    private static bool TryValidateChildren(
        IPrototypeManager prototype,
        ParticleEffectPrototype effect,
        HashSet<ProtoId<ParticleEffectPrototype>> path,
        out string? error)
    {
        if (effect.SubEmitterOnSpawn is { } spawnEffect &&
            !TryValidateFinite(prototype, spawnEffect, path, out error))
        {
            return false;
        }

        if (effect.SubEmitterOnDeath is { } deathEffect &&
            !TryValidateFinite(prototype, deathEffect, path, out error))
        {
            return false;
        }

        error = null;
        return true;
    }
}
