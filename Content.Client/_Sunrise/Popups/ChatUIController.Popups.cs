using Content.Client._Sunrise.Popups;
using Content.Client.Chat.UI;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    internal bool TryShowPopupAction(EntityUid sender, ChatMessage message)
    {
        if (message.Channel != ChatChannel.Emotes)
            return false;

        return _ent.System<SunriseFloatingPopupSystem>().TryAddAction(sender, message.WrappedMessage, SpeechBubbleCap);
    }

    /// <summary>
    /// Показывает сообщение эмоции над головой через общий конвейер эмоций без записи в окно чата.
    /// </summary>
    internal void ShowEmoteAction(EntityUid sender, string message)
    {
        if (!EntityManager.EntityExists(sender) || string.IsNullOrWhiteSpace(message))
            return;

        var chatMsg = new ChatMessage(
            ChatChannel.Emotes,
            message,
            FormattedMessage.EscapeText(message),
            EntityManager.GetNetEntity(sender),
            null);

        EnqueueSpeechBubble(sender, chatMsg, SpeechBubble.SpeechType.Emote);
    }

    // Речь, шёпот и LOOC остаются в чате. Учитываем их фактические границы над персонажем.
    internal void ReserveSpeechBubbles(SunrisePopupPlacement placement)
    {
        foreach (var bubbles in _activeSpeechBubbles.Values)
        {
            foreach (var bubble in bubbles)
            {
                if (bubble.VisibleInTree && bubble.Modulate.A > 0 && bubble.PixelHeight > 0)
                    placement.Reserve((UIBox2)bubble.GlobalPixelRect);
            }
        }
    }
}
