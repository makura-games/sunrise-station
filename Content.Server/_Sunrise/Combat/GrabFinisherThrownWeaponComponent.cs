using Robust.Shared.GameObjects;

namespace Content.Server._Sunrise.Combat;

[RegisterComponent]
public sealed partial class GrabFinisherThrownWeaponComponent : Component
{
    public EntityUid Target;
}
