using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Работающий эмиттер и его живые частицы. Создаётся в <see cref="ParticleSystem"/>.
/// </summary>
public sealed class ActiveEmitter
{
    public ParticleEffectPrototype Proto = default!;

    /// <summary>Предрассчитанные таблицы кривых, общие для всех частиц эффекта.</summary>
    public CompiledParticleEffect Compiled = default!;

    /// <summary>Глубина в цепочке дочерних эмиттеров, у корневого — 0.</summary>
    public int SubEmitterDepth;

    public MapCoordinates MapCoords;

    /// <summary>Смещение точки появления частиц от <see cref="MapCoords"/> в мировых координатах.</summary>
    public Vector2 SpawnOffset => BaseSpawnOffset + AnchorOffset;

    // Переопределение заменяет только смещение прототипа. Смещения вызова и якоря независимы.
    internal Vector2 AdditionalSpawnOffset;
    internal Vector2 AnchorOffset;

    /// <summary>Сущность, за которой следует эмиттер.</summary>
    public EntityUid? AttachedEntity;

    /// <summary>Точка привязки на спрайте <see cref="AttachedEntity"/>, пересчитывается каждый кадр.</summary>
    public ParticleVisualAnchor? VisualAnchor;

    /// <summary>Смещение эффекта и вызова в мировых координатах, без <see cref="VisualAnchor"/>.</summary>
    public Vector2 BaseSpawnOffset => (Overrides?.SpawnOffset ?? Proto.SpawnOffset) + AdditionalSpawnOffset;

    /// <summary>Боковое смещение в координатах спрайта, передаётся точке привязки.</summary>
    public float VisualAnchorLateralOffset;

    /// <summary>Время работы эмиттера в секундах.</summary>
    public float Age;

    /// <summary>Накопитель дробной части частиц между кадрами.</summary>
    public float EmitAccum;

    /// <summary>Эмиттер больше не выпускает частицы; уже выпущенные доживают свой срок.</summary>
    public bool Exhausted;

    /// <summary>
    /// Постоянный эмиттер привязан к сущности, спрятанной в контейнере: не выпускает частицы и не рисуется.
    /// </summary>
    public bool Suppressed;

    /// <summary>Порог качества эмиттера: наибольший из порогов эффекта и слоя оркестра.</summary>
    public ParticleQualityLevel MinimumQuality;

    // У образца в настройках своя детализация и отдельный лимит частиц.
    internal ParticleQualityLevel? PreviewQuality;

    /// <summary>Оттенок, умножаемый на цвет каждой частицы.</summary>
    public Color? ColorOverride;

    /// <summary>Множитель темпа эмиссии, размера и предела числа частиц.</summary>
    public float Intensity = 1f;

    public ParticleRuntimeOverrides? Overrides;

    public Vector2 PreviousPosition;
    public MapId PreviousMapId;

    /// <summary>Скорость эмиттера в мировых координатах: из физики или по разнице позиций.</summary>
    public Vector2 EmitterVelocity;

    public bool VelocityInitialized;

    /// <summary>Мировая точка, на которую направлена эмиссия.</summary>
    public Vector2? TargetPosition;

    /// <summary>Мировое направление эмиссии, если нет ни <see cref="TargetPosition"/>, ни переопределённого угла.</summary>
    public Vector2? EmitDirection;

    /// <summary>Итоговый угол эмиссии в радианах.</summary>
    public float EffectiveEmitAngle;

    /// <summary>Какие всплески из <see cref="ParticleEffectPrototype.Bursts"/> уже сработали.</summary>
    public readonly List<bool> FiredBursts = new();

    /// <summary>Кадры текстуры. У неанимированного спрайта один кадр и пустой <see cref="Delays"/>.</summary>
    public Texture[] Frames = Array.Empty<Texture>();

    public float[] Delays = Array.Empty<float>();

    public int AnimFrame;
    public float AnimTimer;

    /// <summary>Плотный список живых частиц: мёртвые удаляются перестановкой с последней и возвращаются в пул.</summary>
    public readonly List<ParticleData> Particles = new();
}
