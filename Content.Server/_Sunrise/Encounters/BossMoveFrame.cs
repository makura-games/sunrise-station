using Content.Shared._Sunrise.Encounters;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Приём, который босс сейчас выполняет.
/// </summary>
public sealed class BossMoveFrame(BossMoveEntry entry, EntityUid target, TimeSpan start)
{
    /// <summary>
    /// Что выполняется.
    /// </summary>
    public readonly BossMoveEntry Entry = entry;

    /// <summary>
    /// На кого направлен приём.
    /// </summary>
    public EntityUid Target = target;

    /// <summary>
    /// Номер следующей стадии.
    /// </summary>
    public int Stage;

    /// <summary>
    /// Когда она наступит, по часам <see cref="ActiveBossMovesComponent.Time"/>.
    /// </summary>
    public TimeSpan Next = start;

    /// <summary>
    /// Что приём сейчас запрещает боссу.
    /// </summary>
    public BossStance Stance;

    /// <summary>
    /// Как босс сейчас выглядит.
    /// </summary>
    public BossVisualState Visual;

    /// <summary>
    /// Точка появления или запасное место посадки.
    /// </summary>
    public EntityCoordinates Place;

    /// <summary>
    /// Сколько осталось лететь.
    /// </summary>
    public TimeSpan FlightLeft;

    /// <summary>
    /// Сколько приёмов в серии.
    /// </summary>
    public int Count;

    /// <summary>
    /// Номер следующего приёма серии.
    /// </summary>
    public int Index;
}

/// <summary>
/// Что босс не может делать во время приёма. Каждая ступень включает предыдущие.
/// </summary>
public enum BossStance : byte
{
    /// <summary>
    /// Ограничений нет.
    /// </summary>
    Free,

    /// <summary>
    /// Стоит на месте.
    /// </summary>
    Rooted,

    /// <summary>
    /// Ещё и не бьёт: ИИ выключен.
    /// </summary>
    Resting,

    /// <summary>
    /// Ещё и бесплотен: ни столкновений, ни урона.
    /// </summary>
    Phased,
}
