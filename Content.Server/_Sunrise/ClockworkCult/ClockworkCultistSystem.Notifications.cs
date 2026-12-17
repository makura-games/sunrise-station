using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared.Chat;
using Content.Shared.Mobs;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.ClockworkCult;

public sealed partial class ClockworkCultistSystem
{
    [Dependency] private ClockworkBorgUpgradeSystem _borgUpgrade = default!;

    private void InitializeNotifications()
    {
        SubscribeLocalEvent<ClockworkPreparationMessageEvent>(OnPreparationMessage);
        SubscribeLocalEvent<ClockworkCultistComponent, MobStateChangedEvent>(OnCultistMobStateChanged,
            before: [typeof(CogscarabSystem), typeof(ClockworkMarauderSystem), typeof(TriggerOnMobstateChangeSystem)]);
    }

    private void OnPreparationMessage(ClockworkPreparationMessageEvent args)
    {
        if (TryComp<ActorComponent>(args.User, out var actor))
            SendPrivateMessage(actor, args.Message);
    }

    private void OnCultistMobStateChanged(Entity<ClockworkCultistComponent> ent, ref MobStateChangedEvent args)
    {
        if (!TerminatingOrDeleted(ent.Owner) && args.OldMobState != args.NewMobState && args.OldMobState != MobState.Invalid)
            NotifyCultistCasualty(ent, args.NewMobState);

        if (args.NewMobState == MobState.Dead)
            _borgUpgrade.DeconvertDeadBorg(ent.Owner);
    }

    private void NotifyCultistCasualty(Entity<ClockworkCultistComponent> victim, MobState state)
    {
        var messageId = state switch
        {
            MobState.Critical => "clockwork-cultist-critical-notice",
            MobState.Dead => "clockwork-cultist-dead-notice",
            _ => null,
        };
        if (messageId == null)
            return;

        var message = Loc.GetString(messageId, ("name", Name(victim)));
        var cultists = EntityQueryEnumerator<ClockworkCultistComponent, ActorComponent>();
        while (cultists.MoveNext(out var uid, out _, out var actor))
        {
            if (uid == victim.Owner)
                continue;

            SendPrivateMessage(actor, message);
            _audio.PlayGlobal(victim.Comp.CasualtySound, Filter.SinglePlayer(actor.PlayerSession), false);
        }
    }

    /// <summary>
    /// Оформляет культовое оповещение для чата золотым жирным шрифтом.
    /// </summary>
    public static string FormatCultChatMessage(string message)
    {
        return $"[bold][color=#FFD700]{FormattedMessage.EscapeText(message)}[/color][/bold]";
    }

    private void SendPrivateMessage(ActorComponent actor, string message)
    {
        _chatMan.ChatMessageToOne(ChatChannel.Emotes, message, FormatCultChatMessage(message),
            EntityUid.Invalid, false, actor.PlayerSession.Channel, colorOverride: Color.Gold);
    }
}
