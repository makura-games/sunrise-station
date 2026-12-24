using Content.Shared.Actions;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.TileAttacks;

/// <summary>
/// Действие с атакой по тайлам: им бьют мелкие мобы под управлением ИИ и люди, играющие за босса.
/// </summary>
public sealed partial class TileAttackActionEvent : WorldTargetActionEvent
{
    /// <summary>
    /// Какой атакой бить.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TileAttackPrototype> Attack;

    /// <summary>
    /// Бить вокруг указанной точки. Иначе вокруг себя, а точка задаёт только направление.
    /// </summary>
    [DataField]
    public bool AtTarget = true;
}
