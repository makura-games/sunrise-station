using Content.Server._Sunrise.TileAttacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Encounters.Moves;

/// <summary>
/// Выпускает преследователей. Первый за приём идёт за целью, следующие — за другими противниками,
/// а когда противников не хватает, расходятся в разные стороны.
/// </summary>
public sealed partial class ChaserMove : BossMove
{
    /// <summary>
    /// Прототип преследователя.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId<TileAttackChaserComponent> Chaser;

    /// <summary>
    /// Сколько преследователей выпустить.
    /// </summary>
    [DataField]
    public int Count = 1;

    /// <summary>
    /// Сколько преследователей прибавляет каждый противник сверх первого, дробная часть суммы отбрасывается.
    /// </summary>
    [DataField]
    public float CountPerExtraTarget;

    /// <summary>
    /// Предел числа преследователей.
    /// </summary>
    [DataField]
    public int MaxCount = 4;
}
