using System.Numerics;
using Content.Shared._Sunrise.Particles;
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
    public ProtoId<ParticleEffectPrototype> Effect;

    /// <summary>Задержка после запуска оркестра.</summary>
    [DataField]
    public TimeSpan Delay;

    /// <summary>LOD-порог слоя в дополнение к порогу самого эффекта.</summary>
    [DataField]
    public ParticleQualityLevel MinimumQuality;

    /// <summary>Смысловая точка привязки на сущности-источнике.</summary>
    [DataField]
    public ParticleVisualAnchor? Anchor;

    /// <summary>Следует ли эмиттер за источником после создания.</summary>
    [DataField]
    public bool Attach = true;

    /// <summary>Брать ли прямоугольник эмиссии из границ спрайта источника.</summary>
    [DataField]
    public bool FillSourceSprite;

    /// <summary>Доля границ спрайта, которую покрывает прямоугольник эмиссии.</summary>
    [DataField]
    public float SourceSpriteCoverage = 0.85f;

    /// <summary>Смещение в мировых координатах от позиции запуска или точки привязки.</summary>
    [DataField]
    public Vector2 Offset;

    /// <summary>Боковое смещение в координатах спрайта, передаётся точке привязки.</summary>
    [DataField]
    public float LateralOffset;

    /// <summary>Направление из контекста, заменяющее угол эмиссии эффекта.</summary>
    [DataField]
    public ParticleOrchestraDirection Direction;

    /// <summary>Замена раствора конуса эмиссии для этого слоя.</summary>
    [DataField]
    public Angle? SpreadAngle;

    /// <summary>Интенсивность слоя, умножается на интенсивность запуска оркестра.</summary>
    [DataField]
    public float Intensity = 1f;

    /// <summary>Оттенок слоя, применяется до оттенка запуска оркестра.</summary>
    [DataField]
    public Color? ColorOverride;

    /// <summary>Источник оттенка, зависящего от сущности.</summary>
    [DataField]
    public ParticleVisualColorSource ColorSource;

    /// <summary>Оттенок, если <see cref="ColorSource"/> не удалось получить.</summary>
    [DataField]
    public Color? FallbackColor;

    /// <summary>Направления взгляда источника, при которых слой виден. Проверяется при запуске слоя.</summary>
    [DataField]
    public HashSet<Direction>? AllowedFacings;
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
