using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.TileAttacks;

/// <summary>
/// Невидимый преследователь: на каждом шаге сдвигается на тайл к цели и бьёт по этому тайлу.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(TileAttackChaserSystem))]
public sealed partial class TileAttackChaserComponent : Component
{
    /// <summary>
    /// Атака каждого шага.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TileAttackPrototype> Attack;

    /// <summary>
    /// Время между шагами. Чтобы от преследователя можно было убежать, он должен быть медленнее бега.
    /// </summary>
    [DataField]
    public TimeSpan StepDelay = TimeSpan.FromSeconds(0.4);

    /// <summary>
    /// Добавка ко времени между шагами при полной ярости, обычно отрицательная.
    /// </summary>
    [DataField]
    public TimeSpan StepDelayPerRage;

    /// <summary>
    /// Сколько шагов он идёт прямо, прежде чем снова прицелиться.
    /// </summary>
    [DataField]
    public int StepsPerTurn = 4;

    /// <summary>
    /// Сколько он живёт.
    /// </summary>
    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Если задано, он не идёт, а каждый шаг появляется не дальше стольких тайлов от цели: 0 — всегда под ней.
    /// </summary>
    [DataField]
    public int? TargetSpread;

    /// <summary>
    /// Кто его выпустил.
    /// </summary>
    [ViewVariables]
    public EntityUid Caster;

    /// <summary>
    /// За кем он идёт.
    /// </summary>
    [ViewVariables]
    public EntityUid Target;

    /// <summary>
    /// Ярость выпустившего на момент запуска.
    /// </summary>
    [ViewVariables]
    public float Rage;

    /// <summary>
    /// Сетка, по тайлам которой он идёт.
    /// </summary>
    [ViewVariables]
    public EntityUid Grid;

    /// <summary>
    /// Тайл, на котором он сейчас. Сама сущность не двигается.
    /// </summary>
    [ViewVariables]
    public Vector2i Tile;

    /// <summary>
    /// Куда он идёт.
    /// </summary>
    [ViewVariables]
    public Vector2i Direction;

    /// <summary>
    /// Сколько шагов осталось до поворота.
    /// </summary>
    [ViewVariables]
    public int StepsLeft;

    /// <summary>
    /// Когда следующий шаг.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextStep;

    /// <summary>
    /// Когда он исчезнет.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;
}
