using Robust.Shared.Prototypes;

namespace Content.Shared.Radio.Components;

public sealed partial class EncryptionKeyHolderComponent
{
    [ViewVariables]
    public HashSet<ProtoId<RadioChannelPrototype>> ReceiveOnlyChannels = new();
}
