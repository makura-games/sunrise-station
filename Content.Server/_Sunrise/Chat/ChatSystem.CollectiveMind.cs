using Content.Shared.Chat;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Отправляет локальный шёпот сущности без маршрутизации через радио, коллективный разум или похитителей.
    /// </summary>
    public void SendCollectiveMindWhisper(
        EntityUid source,
        string message,
        ChatTransmitRange range = ChatTransmitRange.Normal,
        bool hideLog = true,
        bool ignoreActionBlocker = false)
    {
        SendEntityWhisper(source, message, range, null, null, hideLog, ignoreActionBlocker);
    }
}
