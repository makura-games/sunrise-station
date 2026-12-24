using Content.Shared.Examine;
using Robust.Shared.Prototypes;

namespace Content.Shared.Radio.EntitySystems;

public sealed partial class EncryptionKeySystem
{
    private void ExamineReceiveOnlyChannels(HashSet<ProtoId<RadioChannelPrototype>> channels, ExaminedEvent args)
    {
        foreach (var channel in channels)
        {
            var prototype = ProtoMan.Index(channel);
            args.PushMarkup(Loc.GetString("sunrise-encryption-channel-receive-only",
                ("channel", prototype.LocalizedName), ("color", prototype.Color)));
        }
    }
}
