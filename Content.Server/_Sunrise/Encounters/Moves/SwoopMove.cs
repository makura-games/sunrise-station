using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Encounters.Moves;

/// <summary>
/// Взлёт, неуязвимый полёт к цели и удар при посадке. Садится только на арену и не на чужие сетки.
/// </summary>
public sealed partial class SwoopMove : BossMove
{
    /// <summary>
    /// Атака посадки. Начинается, когда место уже выбрано, а босс касается земли одновременно с её первым ударом.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TileAttackPrototype> Attack;

    /// <summary>
    /// Сколько босс отрывается от земли. В это время его ещё можно ударить.
    /// </summary>
    [DataField]
    public TimeSpan LiftTime = TimeSpan.FromSeconds(0.4);

    /// <summary>
    /// Сколько босс набирает высоту, прежде чем полететь к цели.
    /// </summary>
    [DataField]
    public TimeSpan ClimbTime = TimeSpan.FromSeconds(0.6);

    /// <summary>
    /// Скорость полёта в тайлах в секунду.
    /// </summary>
    [DataField]
    public float Speed = 12f;

    /// <summary>
    /// Самый короткий полёт.
    /// </summary>
    [DataField]
    public TimeSpan MinFlyTime = TimeSpan.FromSeconds(0.2);

    /// <summary>
    /// Самый долгий полёт: к дальней цели босс летит быстрее обычного.
    /// </summary>
    [DataField]
    public TimeSpan MaxFlyTime = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Сколько тайлов вокруг места посадки должны быть свободны. То, что разрушит сама посадка, не мешает.
    /// </summary>
    [DataField]
    public int Clearance = 1;

    /// <summary>
    /// Сколько босс приходит в себя после посадки: лучшее время, чтобы его бить.
    /// </summary>
    [DataField]
    public TimeSpan RecoveryTime = TimeSpan.FromSeconds(1);
}
