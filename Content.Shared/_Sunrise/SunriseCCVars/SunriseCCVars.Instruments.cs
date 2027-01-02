using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Длина окна, за которое считаются команды управления инструментом, в секундах.
    /// </summary>
    public static readonly CVarDef<float> InstrumentCommandRateLimitPeriod =
        CVarDef.Create("instrument.command_rate_limit_period", 1f, CVar.SERVERONLY);

    /// <summary>
    /// Сколько любых команд управления инструментом игрок может отправить за одно окно.
    /// </summary>
    public static readonly CVarDef<int> InstrumentCommandRateLimitCount =
        CVarDef.Create("instrument.command_rate_limit_count", 30, CVar.SERVERONLY);

    /// <summary>
    /// Длина окна, за которое считаются запуски воспроизведения, в секундах.
    /// </summary>
    public static readonly CVarDef<float> InstrumentPlaybackRateLimitPeriod =
        CVarDef.Create("instrument.playback_rate_limit_period", 5f, CVar.SERVERONLY);

    /// <summary>
    /// Сколько раз за одно окно игрок может запустить воспроизведение, вступить в группу или сменить список дорожек.
    /// Открытие одного MIDI-файла расходует две единицы: запуск и список дорожек.
    /// </summary>
    public static readonly CVarDef<int> InstrumentPlaybackRateLimitCount =
        CVarDef.Create("instrument.playback_rate_limit_count", 8, CVar.SERVERONLY);
}
