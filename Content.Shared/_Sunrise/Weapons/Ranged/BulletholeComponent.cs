using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Weapons.Ranged;

[RegisterComponent]
[Access(typeof(BulletholeSystem))]
public sealed partial class BulletholeComponent : Component
{
    public int BulletholeCount;

    public int BulletholeState;
}

[RegisterComponent]
[Access(typeof(BulletholeSystem))]
public sealed partial class BulletholeGeneratorComponent : Component
{
}

[Serializable, NetSerializable]
public enum BulletholeVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum BulletholeVisualsLayers : byte
{
    Bullethole,
}
