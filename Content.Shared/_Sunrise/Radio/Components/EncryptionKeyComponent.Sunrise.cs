using Robust.Shared.Prototypes;

namespace Content.Shared.Radio.Components;

public sealed partial class EncryptionKeyComponent
{
    [DataField]
    public HashSet<ProtoId<RadioChannelPrototype>> ReceiveOnlyChannels = new();
}
