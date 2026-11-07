using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// SunriseWallGear.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkWallGearComponent : Component
{
    [DataField]
    public EntProtoId SolidWallPrototype = "WallClock";

    [DataField]
    public EntProtoId FalseWallPrototype = "WallClockFalse";

    [DataField]
    public EntProtoId DisassembleResultPrototype = "SheetBrass1";

    [DataField]
    public TimeSpan DisassembleTime = TimeSpan.FromSeconds(2);
}
