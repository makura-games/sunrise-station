using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Chat;

namespace Content.Server._Sunrise.ClockworkCult.Items;

/// <summary>
/// Server-side handler for Midas Touch incantation whispers.
/// </summary>
public sealed partial class ClockworkMidasServerSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkMidasAppliedEvent>(OnMidasApplied);
    }

    private void OnMidasApplied(ref ClockworkMidasAppliedEvent ev)
    {
        if (Deleted(ev.User) || string.IsNullOrWhiteSpace(ev.Phrase))
            return;

        _chat.TrySendInGameICMessage(ev.User, ev.Phrase, InGameICChatType.Whisper, ChatTransmitRange.Normal);
    }
}
