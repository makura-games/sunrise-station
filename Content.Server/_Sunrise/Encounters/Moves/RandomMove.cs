namespace Content.Server._Sunrise.Encounters.Moves;

/// <summary>
/// Один случайный приём из подходящих. Шанс варианта здесь работает как его вес.
/// </summary>
public sealed partial class RandomMove : BossMove
{
    /// <summary>
    /// Из чего выбирать.
    /// </summary>
    [DataField(required: true)]
    public List<BossMoveEntry> Options = new();
}
