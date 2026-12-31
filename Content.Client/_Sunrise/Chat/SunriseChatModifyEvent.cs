using Content.Shared.Chat;

namespace Content.Client._Sunrise.Chat;

/// <summary>
/// Клиентское событие для модификации входящего сообщения чата перед его обработкой и отображением.
/// </summary>
public sealed class SunriseChatModifyEvent : EntityEventArgs
{
    public ChatMessage Message;
    public bool Cancelled;

    public SunriseChatModifyEvent(ChatMessage message)
    {
        Message = message;
    }
}
