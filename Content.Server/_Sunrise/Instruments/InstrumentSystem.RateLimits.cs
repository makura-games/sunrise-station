using System.Diagnostics.CodeAnalysis;
using Content.Server.Players.RateLimiting;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Instruments;
using Content.Shared.Players.RateLimiting;
using Robust.Shared.Enums;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

/// <summary>
/// Ограничивает частоту команд управления инструментом.
/// </summary>
/// <remarks>
/// Команда остановки не попадает под строгий лимит воспроизведения: повторная остановка ничего не рассылает,
/// а число настоящих остановок уже ограничено числом запусков.
/// </remarks>
public sealed partial class InstrumentSystem
{
    /// <summary>
    /// Общий лимит на все команды. Проверяется до поиска препятствий, поэтому спам не нагружает сервер.
    /// </summary>
    private const string CommandRateLimitKey = "InstrumentCommand";

    /// <summary>
    /// Строгий лимит на дорогие команды: каждый запуск заставляет всех игроков рядом заново создать синтезатор.
    /// </summary>
    private const string PlaybackRateLimitKey = "InstrumentPlayback";

    [Dependency] private PlayerRateLimitManager _rateLimit = default!;

    private void InitializeRateLimits()
    {
        _rateLimit.Register(CommandRateLimitKey,
            new RateLimitRegistration(SunriseCCVars.InstrumentCommandRateLimitPeriod,
                SunriseCCVars.InstrumentCommandRateLimitCount,
                null));

        _rateLimit.Register(PlaybackRateLimitKey,
            new RateLimitRegistration(SunriseCCVars.InstrumentPlaybackRateLimitPeriod,
                SunriseCCVars.InstrumentPlaybackRateLimitCount,
                null));
    }

    /// <summary>
    /// Единая точка входа для команд управления: проверяет общий лимит и право игрока управлять инструментом.
    /// </summary>
    private bool TryAcceptInstrumentCommand(
        NetEntity netUid,
        EntitySessionEventArgs args,
        out EntityUid uid,
        out EntityUid user,
        [NotNullWhen(true)] out InstrumentComponent? instrument)
    {
        uid = EntityUid.Invalid;
        user = EntityUid.Invalid;
        instrument = null;

        return TryCountAction(args.SenderSession, CommandRateLimitKey)
               && TryValidateInstrumentRequest(netUid, args, out uid, out user, out instrument, requireActiveInstrument: true);
    }

    /// <summary>
    /// Расходует лимит дорогих команд.
    /// </summary>
    private bool TryCountPlaybackAction(ICommonSession session)
    {
        return TryCountAction(session, PlaybackRateLimitKey);
    }

    /// <summary>
    /// Сообщает игроку, что сервер не принял запуск. Клиент останавливает свой синтезатор и сам повторяет попытку,
    /// иначе он играл бы мелодию, которую больше никто не слышит.
    /// </summary>
    private void RejectPlayback(NetEntity instrument, ICommonSession session)
    {
        RaiseNetworkEvent(new InstrumentStopMidiEvent(instrument), session);
    }

    private bool TryCountAction(ICommonSession session, string key)
    {
        // Сообщение могло дождаться обработки уже после отключения игрока, менеджер лимитов на это бросает исключение.
        return session.Status != SessionStatus.Disconnected
               && _rateLimit.CountAction(session, key) == RateLimitStatus.Allowed;
    }
}
