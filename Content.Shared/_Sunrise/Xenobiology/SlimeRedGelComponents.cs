using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Xenobiology;

[RegisterComponent]
public sealed partial class SlimeRedGelComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class SlimeRedGelCoatedComponent : Component;
