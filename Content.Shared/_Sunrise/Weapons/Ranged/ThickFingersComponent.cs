using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Weapons.Ranged;

/// <summary>Стрелку нужна увеличенная спусковая скоба.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ThickFingersComponent : Component
{
    public TimeSpan NextGunPopup;
}
