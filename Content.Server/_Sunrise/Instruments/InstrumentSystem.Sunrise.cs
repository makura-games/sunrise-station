using System.Diagnostics.CodeAnalysis;
using Content.Server.Administration.Managers;
using Content.Server.Interaction;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Instruments;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

public sealed partial class InstrumentSystem
{
    // Проверка доступа исполнителя и сетевых ограничений до рассылки MIDI.
    [Dependency] private IBanManager _banManager = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private InteractionSystem _interaction = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    private readonly Dictionary<NetUserId, MidiAccountState> _sessionMidiRateLimits = [];

    private void InitializeAbuse()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanUp);
    }

    private void OnCleanUp(RoundRestartCleanupEvent ev)
    {
        _sessionMidiRateLimits.Clear();
    }

    private bool TryValidateInstrumentRequest(
        NetEntity netUid,
        EntitySessionEventArgs args,
        out EntityUid uid,
        out EntityUid user,
        [NotNullWhen(true)] out InstrumentComponent? instrument,
        bool requireActiveInstrument = false,
        bool requirePlaying = false)
    {
        uid = EntityUid.Invalid;
        user = EntityUid.Invalid;
        instrument = null;

        var resolvedUid = GetEntity(netUid);
        if (!TryComp(resolvedUid, out instrument))
            return false;

        if (args.SenderSession.AttachedEntity is not { Valid: true } attached)
            return false;

        if (GetInstrumentPlayer(resolvedUid) != attached)
            return false;

        if (requireActiveInstrument && !HasComp<ActiveInstrumentComponent>(resolvedUid))
            return false;

        if (requirePlaying && !instrument.Playing)
            return false;

        if (!CanUseInstrument(attached, resolvedUid, instrument))
            return false;

        uid = resolvedUid;
        user = attached;
        return true;
    }

    private bool CanUseInstrument(EntityUid user, EntityUid uid, InstrumentComponent instrument)
    {
        if (user == uid)
            return true;

        if (instrument.Handheld
            && (!_container.TryGetContainingContainer((uid, null, null), out var container)
                || container.Owner != user))
        {
            return false;
        }

        if (!_actionBlocker.CanInteract(user, uid))
            return false;

        return _interaction.InRangeUnobstructed(user, uid);
    }

    private bool CanJoinInstrumentBand(EntityUid uid, EntityUid user, EntityUid master, InstrumentComponent masterInstrument)
    {
        if (uid == master
            || masterInstrument.Master != null
            || !HasComp<ActiveInstrumentComponent>(master))
        {
            return false;
        }

        if (GetInstrumentPlayer(master) is not { } masterPlayer)
            return false;

        return _examineSystem.InRangeUnOccluded(uid,
            master,
            MaxInstrumentBandRange,
            entity => entity == masterPlayer || entity == user);
    }

    internal MidiAccountState GetMidiAccount(NetUserId userId)
    {
        if (!_sessionMidiRateLimits.TryGetValue(userId, out var account))
        {
            account = new MidiAccountState();
            _sessionMidiRateLimits.Add(userId, account);
        }

        return account;
    }

    private void TryRelayMidi(InstrumentMidiEventEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var account = GetMidiAccount(session.UserId);
        if (account.Banned)
            return;

        var now = _timing.RealTime;
        var flags = account.RecordBatch(msg, now, MaxMidiEventsPerBatch, MaxMidiEventsPerSecond,
            MaxMidiBatchesPerSecond, out var events);

        // Учитываем весь входящий трафик, но опоздавшие пакеты после остановки не дают варнов.
        if (!TryValidateInstrumentRequest(msg.Uid, args, out var uid, out var user, out var instrument,
                requireActiveInstrument: true, requirePlaying: true) ||
            instrument.Master != null || instrument.MidiPlayback is not { } playback)
            return;

        if ((flags & MidiViolation.InvalidData) == 0)
            flags |= playback.Apply(events, now);

        if ((flags & ~MidiViolation.SameTick) == MidiViolation.None && !playback.ChordOverflow)
        {
            RaiseInstrumentMidiEvent(uid, msg, user);
            return;
        }

        // Отброшенный пакет мог содержать NoteOff. Останавливаем всю партию у слушателей.
        var dropped = instrument.BatchesDropped;
        Clean(uid, instrument);
        if (flags is MidiViolation.PacketRate or MidiViolation.SameTick)
        {
            instrument.BatchesDropped = dropped + 1;
            return;
        }

        if (!account.TryWarn(flags, now))
            return;

        _bui.CloseUi(uid, InstrumentUiKey.Key);
        _adminLogSystem.Add(LogType.Instrument, LogImpact.High,
            $"MIDI SoB: {ToPrettyString(user)} ({session.UserId}) on {ToPrettyString(uid)} triggered {flags}, batch={msg.EventCount}, voices={playback.Voices}, flags={account.FlagCount}, warns={account.Warnings}/{MidiAccountState.BanThreshold}");

        if (!account.Banned)
        {
            _popup.PopupEntity(Loc.GetString("sunrise-midi-anticheat-warning",
                ("count", account.Warnings), ("limit", MidiAccountState.BanThreshold)), uid, user, PopupType.LargeCaution);
            return;
        }

        var ban = new CreateServerBanInfo(account.BanReason);
        ban.AddUser(session.UserId, session.Name);
        ban.WithSeverity(NoteSeverity.High);
        _banManager.CreateServerBan(ban);
    }

    private void RaiseInstrumentMidiEvent(EntityUid uid, InstrumentMidiEventEvent msg, EntityUid? excludedUser = null)
    {
        var filter = Filter.Pvs(uid, entityManager: EntityManager);

        if (excludedUser != null)
            filter.RemoveWhereAttachedEntity(entity => entity == excludedUser.Value);

        RaiseNetworkEvent(msg, filter);
    }

    private void RaiseInstrumentStopEvent(EntityUid uid, InstrumentStopMidiEvent msg, EntityUid? excludedUser = null)
    {
        var filter = Filter.Pvs(uid, entityManager: EntityManager);

        if (excludedUser != null)
            filter.RemoveWhereAttachedEntity(entity => entity == excludedUser.Value);

        RaiseNetworkEvent(msg, filter);
    }
}
