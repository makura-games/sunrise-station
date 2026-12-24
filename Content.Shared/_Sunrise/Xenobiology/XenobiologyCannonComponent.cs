using Robust.Shared.GameObjects;

namespace Content.Shared._Sunrise.Xenobiology;

[RegisterComponent]
public sealed partial class XenobiologyCannonComponent : Component
{
    [ViewVariables(VVAccess.ReadWrite)]
    public bool Discharging;
}
