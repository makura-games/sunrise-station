using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.NetTextures;

/// <summary>
/// Уведомление от сервера об отмене передачи ресурса NetTextures без UDP-fallback.
/// Позволяет клиенту отложенно повторить запрос по WebSocket или пометить ресурс недоступным.
/// </summary>
public sealed class NetTextureTransferRejectedMessage : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.String;

    public string ResourcePath { get; set; } = string.Empty;
    public bool Retryable { get; set; }

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        ResourcePath = buffer.ReadString();
        Retryable = buffer.ReadBoolean();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(ResourcePath);
        buffer.Write(Retryable);
    }
}
