using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Свойство сущности, из которого клиент берёт оттенок оркестра.
/// </summary>
[Serializable, NetSerializable]
public enum ParticleVisualColorSource : byte
{
    None,
    SourcePointLight,
    TargetSpriteDominant,
}

/// <summary>
/// Настройки одного запуска оркестра, чтобы не дублировать его слои в прототипах сущностей.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class ParticleOrchestraSpecifier
{
    public ParticleOrchestraSpecifier()
    {
    }

    public ParticleOrchestraSpecifier(ProtoId<ParticleOrchestraPrototype> orchestra)
    {
        Orchestra = orchestra;
    }

    /// <summary>Оркестр, который нужно запустить.</summary>
    [DataField(required: true)]
    public ProtoId<ParticleOrchestraPrototype> Orchestra;

    /// <summary>Оттенок, умножаемый на вычисленный динамический оттенок.</summary>
    [DataField]
    public Color? ColorOverride;

    /// <summary>Свойство сущности, из которого берётся оттенок оркестра.</summary>
    [DataField]
    public ParticleVisualColorSource ColorSource;

    /// <summary>Оттенок, если <see cref="ColorSource"/> не удалось получить.</summary>
    [DataField]
    public Color? FallbackColor;

    /// <summary>Общий множитель интенсивности всех слоёв.</summary>
    [DataField]
    public float Intensity = 1f;

    /// <summary>Общее смещение всех слоёв в мировых координатах.</summary>
    [DataField]
    public Vector2 SpawnOffset;
}
