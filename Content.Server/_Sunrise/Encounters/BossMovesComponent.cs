namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Приёмы босса с <see cref="BossEncounterComponent"/>. Пока идёт бой, босс раз в паузу проходит список сверху вниз
/// и выполняет первый приём, который подошёл по условиям и по шансу.
/// </summary>
[RegisterComponent, Access(typeof(BossMoveSystem))]
public sealed partial class BossMovesComponent : Component
{
    /// <summary>
    /// При какой доле потерянного здоровья ярость достигает единицы.
    /// </summary>
    [DataField]
    public float RageFullAt = 1f;

    /// <summary>
    /// Пауза от конца одного приёма до выбора следующего.
    /// </summary>
    [DataField]
    public TimeSpan Pause = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Добавка к паузе при полной ярости, обычно отрицательная.
    /// </summary>
    [DataField]
    public TimeSpan PausePerRage;

    /// <summary>
    /// Приёмы по убыванию важности.
    /// </summary>
    [DataField(required: true)]
    public List<BossMoveEntry> Moves = new();
}
