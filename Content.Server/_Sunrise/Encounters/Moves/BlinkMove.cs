using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Encounters.Moves;

/// <summary>
/// Телепортация к цели, на ближайший к ней свободный тайл арены. Обе точки в этот момент атакуются.
/// </summary>
public sealed partial class BlinkMove : BossMove
{
    /// <summary>
    /// Атака на месте старта и на месте появления, начинается вместе с приёмом.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TileAttackPrototype> Attack;

    /// <summary>
    /// Сколько босс ещё стоит на старом месте и его можно ударить.
    /// </summary>
    [DataField]
    public TimeSpan Windup = TimeSpan.FromSeconds(0.45);

    /// <summary>
    /// Сколько босс исчезает, прежде чем оказаться на новом месте.
    /// </summary>
    [DataField]
    public TimeSpan FadeTime = TimeSpan.FromSeconds(0.3);

    /// <summary>
    /// Сколько босс появляется на новом месте. До конца появления он неуязвим.
    /// </summary>
    [DataField]
    public TimeSpan AppearTime = TimeSpan.FromSeconds(0.15);
}
