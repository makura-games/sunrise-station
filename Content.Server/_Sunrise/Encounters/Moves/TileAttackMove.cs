using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Encounters.Moves;

/// <summary>
/// Одна атака по тайлам. Приём кончается сразу после её начала, босс всё это время ходит как обычно.
/// </summary>
public sealed partial class TileAttackMove : BossMove
{
    /// <summary>
    /// Какой атакой бить.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TileAttackPrototype> Attack;

    /// <summary>
    /// Бить вокруг цели. Иначе вокруг себя, а цель задаёт только направление.
    /// </summary>
    [DataField]
    public bool AtTarget = true;
}
