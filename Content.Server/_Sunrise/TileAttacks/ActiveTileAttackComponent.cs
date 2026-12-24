using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.TileAttacks;

/// <summary>
/// Идущая атака по тайлам. Живёт на отдельной невидимой сущности, поэтому переживает своего атакующего.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(TileAttackSystem))]
public sealed partial class ActiveTileAttackComponent : Component
{
    /// <summary>
    /// Начало атаки, от него отсчитаны все шаги.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan StartTime;

    /// <summary>
    /// Прототип атаки.
    /// </summary>
    [ViewVariables]
    public ProtoId<TileAttackPrototype> Attack;

    /// <summary>
    /// Кто атакует. К концу атаки может быть уже удалён.
    /// </summary>
    [ViewVariables]
    public EntityUid Caster;

    /// <summary>
    /// Атакующий начал атаку уже мёртвым: предсмертный удар не отменяет даже исчезновение тела.
    /// </summary>
    [ViewVariables]
    public bool CasterWasDead;

    /// <summary>
    /// Сетка, в тайлах которой посчитана атака.
    /// </summary>
    [ViewVariables]
    public EntityUid Grid;

    /// <summary>
    /// Центральный тайл.
    /// </summary>
    [ViewVariables]
    public Vector2i Centre;

    /// <summary>
    /// Непустые шаги по порядку.
    /// </summary>
    [ViewVariables]
    public List<TileAttackStep> Steps = new();

    /// <summary>
    /// К какому шагу относится тайл.
    /// </summary>
    [ViewVariables]
    public Dictionary<Vector2i, int> TileSteps = new();

    /// <summary>
    /// Кого и на каком шаге уже ударили. Если атака бьёт один раз, вместо шага стоит -1.
    /// </summary>
    [ViewVariables]
    public HashSet<(EntityUid Victim, int Step)> Hits = new();

    /// <summary>
    /// Сколько шагов уже показало предупреждение.
    /// </summary>
    [ViewVariables]
    public int Shown;

    /// <summary>
    /// Сколько шагов уже ударило.
    /// </summary>
    [ViewVariables]
    public int Landed;

    /// <summary>
    /// Сколько шагов уже перестало бить.
    /// </summary>
    [ViewVariables]
    public int Finished;
}

/// <summary>
/// Тайлы, которые бьются одновременно.
/// </summary>
/// <param name="Offset">Когда появляется предупреждение, от начала атаки.</param>
/// <param name="Tiles">Тайлы сетки.</param>
/// <param name="Bounds">Прямоугольник вокруг тайлов в координатах сетки.</param>
public readonly record struct TileAttackStep(TimeSpan Offset, List<Vector2i> Tiles, Box2 Bounds);
