using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared.Abilities.Mime;
using Content.Shared.Chat;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

// ReSharper disable once CheckNamespace
namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    [Dependency] private IGameTiming _clockworkTiming = default!;

    private static readonly ProtoId<CollectiveMindPrototype> ClockworkChannel = "ClockworkCult";
    private readonly Queue<ClockworkMessage> _clockworkMessages = new();

    private readonly record struct ClockworkMessage(EntityUid Source, CollectiveMindComponent Mind,
        string Text, bool Silent, TimeSpan Due);

    private bool IsClockworkAutomaton(EntityUid uid) =>
        HasComp<BorgChassisComponent>(uid) || HasComp<StationAiHeldComponent>(uid) ||
        HasComp<StationAiCoreComponent>(uid) || HasComp<CogscarabComponent>(uid);

    private bool UsesClockworkGesture(EntityUid uid) =>
        !_actionBlocker.CanSpeak(uid) || TryComp<MimePowersComponent>(uid, out var mime) && mime.Enabled;

    private bool PrepareClockworkMessage(EntityUid source, string text, CollectiveMindComponent mind)
    {
        if (IsClockworkAutomaton(source) || HasComp<ClockworkSoulVesselComponent>(source))
            return false;

        var silent = UsesClockworkGesture(source);
        if (silent)
            SendEntityEmote(source, Loc.GetString("clockwork-chat-gesture"), ChatTransmitRange.Normal,
                null, hideLog: true, checkEmote: false);
        else
            SendCollectiveMindWhisper(source, Loc.GetString("clockwork-chat-invocation"));

        _clockworkMessages.Enqueue(new ClockworkMessage(source, mind, text, silent,
            _clockworkTiming.CurTime + TimeSpan.FromSeconds(1)));
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        while (_clockworkMessages.TryPeek(out var message))
        {
            var source = message.Source;
            if (TerminatingOrDeleted(source))
            {
                _clockworkMessages.Dequeue();
                continue;
            }

            if (message.Due > _clockworkTiming.CurTime)
                break;

            _clockworkMessages.Dequeue();
            if (_mobStateSystem.IsDead(source) ||
                !TryComp<CollectiveMindComponent>(source, out var mind) || mind != message.Mind ||
                !mind.Minds.Contains(ClockworkChannel) || !ProtoMan.TryIndex(ClockworkChannel, out var channel))
                continue;

            DeliverCollectiveMindChat(source, message.Text, channel, message.Silent || UsesClockworkGesture(source));
        }
    }
}
