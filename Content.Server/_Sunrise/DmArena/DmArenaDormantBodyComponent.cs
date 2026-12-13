using Robust.Shared.Network;

namespace Content.Server._Sunrise.DmArena;

[RegisterComponent]
public sealed partial class DmArenaDormantBodyComponent : Component
{
    [ViewVariables]
    public NetUserId UserId;
}
