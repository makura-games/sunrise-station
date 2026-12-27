using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Particles.Prototypes;

/// <summary>
/// Какое мировое направление из контекста запуска оркестр передаёт слою.
/// </summary>
public enum ParticleOrchestraDirection : byte
{
    Prototype,
    Movement,
    OppositeMovement,
    SourceToPosition,
    PositionToSource,
    SourceToTarget,
    TargetToSource,
    SourceFacing,
}

/// <summary>
/// Один слой составного эффекта: отдельный эмиттер со своей привязкой и интенсивностью.
/// </summary>
[DataDefinition]
public sealed partial class ParticleOrchestraLayerData
{
    [DataField(required: true)]
    public ProtoId<ParticleEffectPrototype> Effect { get; private set; }

    /// <summary>Задержка после запуска оркестра.</summary>
    [DataField]
    public TimeSpan Delay { get; private set; }

    /// <summary>LOD-порог слоя в дополнение к порогу самого эффекта.</summary>
    [DataField]
    public ParticleQualityLevel MinimumQuality { get; private set; }

    /// <summary>Смысловая точка привязки на сущности-источнике.</summary>
    [DataField]
    public ParticleVisualAnchor? Anchor { get; private set; }

    /// <summary>Следует ли эмиттер за источником после создания.</summary>
    [DataField]
    public bool Attach { get; private set; } = true;

    /// <summary>Брать ли прямоугольник эмиссии из границ спрайта источника.</summary>
    [DataField]
    public bool FillSourceSprite { get; private set; }

    /// <summary>Доля границ спрайта, которую покрывает прямоугольник эмиссии.</summary>
    [DataField]
    public float SourceSpriteCoverage { get; private set; } = 0.85f;

    /// <summary>Смещение в мировых координатах от позиции запуска или точки привязки.</summary>
    [DataField]
    public Vector2 Offset { get; private set; }

    /// <summary>Боковое смещение в координатах спрайта, передаётся точке привязки.</summary>
    [DataField]
    public float LateralOffset { get; private set; }

    /// <summary>
    /// Направление из контекста, заменяющее угол эмиссии эффекта. В оркестре с постоянными слоями
    /// пересчитывается каждый кадр, в остальных остаётся таким, каким было при запуске слоя.
    /// </summary>
    [DataField]
    public ParticleOrchestraDirection Direction { get; private set; }

    /// <summary>Замена раствора конуса эмиссии для этого слоя.</summary>
    [DataField]
    public Angle? SpreadAngle { get; private set; }

    /// <summary>Интенсивность слоя, умножается на интенсивность запуска оркестра.</summary>
    [DataField]
    public float Intensity { get; private set; } = 1f;

    /// <summary>Оттенок слоя, применяется до оттенка запуска оркестра.</summary>
    [DataField]
    public Color? ColorOverride { get; private set; }

    /// <summary>Источник оттенка, зависящего от сущности.</summary>
    [DataField]
    public ParticleVisualColorSource ColorSource { get; private set; }

    /// <summary>Оттенок, если <see cref="ColorSource"/> не удалось получить.</summary>
    [DataField]
    public Color? FallbackColor { get; private set; }

    /// <summary>Направления взгляда источника, при которых слой виден. Проверяется при запуске слоя.</summary>
    [DataField]
    public HashSet<Direction>? AllowedFacings { get; private set; }
}

/// <summary>
/// Составной визуальный эффект из независимо настраиваемых слоёв частиц.
/// </summary>
[Prototype]
public sealed partial class ParticleOrchestraPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<ParticleOrchestraPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance, AbstractDataField]
    public bool Abstract { get; private set; }

    /// <summary>Слои оркестра: каждый запускает свой эффект, все проигрываются одновременно с учётом задержек.</summary>
    [DataField(required: true)]
    public List<ParticleOrchestraLayerData> Layers { get; private set; } = [];
}
