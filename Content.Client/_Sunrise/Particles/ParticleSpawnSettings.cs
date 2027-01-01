using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Необязательные настройки запуска эффекта через <see cref="ParticleSystem"/>.
/// </summary>
public readonly record struct ParticleSpawnSettings()
{
    /// <summary>Сущность, за которой эмиттер будет следовать.</summary>
    public EntityUid? AttachedEntity { get; init; }

    /// <summary>Оттенок, умножаемый на цвет частиц.</summary>
    public Color? ColorOverride { get; init; }

    /// <summary>Переопределения полей прототипа, применяются до первого всплеска.</summary>
    public ParticleRuntimeOverrides? Overrides { get; init; }

    /// <summary>
    /// Начальная скорость эмиттера. Нужна всплескам с <see cref="ParticleEffectPrototype.InheritVelocity"/>:
    /// они выпускают частицы до первого кадра, когда скорость ещё не измерена.
    /// </summary>
    public Vector2? InitialVelocity { get; init; }

    /// <summary>Множитель темпа эмиссии, размера и предела числа частиц.</summary>
    public float Intensity { get; init; } = 1f;

    /// <summary>
    /// Смещение точки появления частиц в мировых координатах, добавляется к смещению из прототипа.
    /// </summary>
    public Vector2 SpawnOffset { get; init; }

    /// <summary>Точка привязки на спрайте <see cref="AttachedEntity"/>.</summary>
    public ParticleVisualAnchor? VisualAnchor { get; init; }

    /// <summary>Боковое смещение точки привязки в координатах спрайта.</summary>
    public float VisualAnchorLateralOffset { get; init; }

    /// <summary>Дополнительный LOD-порог поверх порога эффекта.</summary>
    public ParticleQualityLevel MinimumQuality { get; init; }

    /// <summary>Мировая точка, на которую направлена эмиссия.</summary>
    public Vector2? TargetPosition { get; init; }

    /// <summary>Мировое направление эмиссии. Уступает <see cref="TargetPosition"/> и углу из <see cref="Overrides"/>.</summary>
    public Vector2? EmitDirection { get; init; }

    /// <summary>Глубина в цепочке дочерних эмиттеров, у корневого — 0.</summary>
    public int SubEmitterDepth { get; init; }
}
