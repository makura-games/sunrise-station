using Robust.Shared.Audio;

namespace Content.Server._Sunrise.Encounters.Moves;

/// <summary>
/// Несколько приёмов подряд, при желании с замахом. У каждого проверяются свои условия и шанс,
/// неподходящие пропускаются без задержки.
/// </summary>
public sealed partial class SeriesMove : BossMove
{
    /// <summary>
    /// Приёмы серии. Если их меньше, чем <see cref="Count"/>, список начинается сначала.
    /// </summary>
    [DataField(required: true)]
    public List<BossMoveEntry> Moves = new();

    /// <summary>
    /// Длина серии. По умолчанию каждый приём по разу.
    /// </summary>
    [DataField]
    public int? Count;

    /// <summary>
    /// Сколько приёмов прибавляет полная ярость, дробная часть отбрасывается.
    /// </summary>
    [DataField]
    public float CountPerRage;

    /// <summary>
    /// Время между началами соседних приёмов. Более долгий приём следующий всё равно дождётся.
    /// </summary>
    [DataField]
    public TimeSpan Interval;

    /// <summary>
    /// Замах перед первым приёмом.
    /// </summary>
    [DataField]
    public TimeSpan Windup;

    /// <summary>
    /// Звук в начале серии.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    /// Босс не сходит с места, пока серия не кончится.
    /// </summary>
    [DataField]
    public bool Root;

    /// <summary>
    /// Серия обрывается, если до цели осталось не больше стольких тайлов.
    /// </summary>
    [DataField]
    public float? StopRange;
}
