using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// DoAfter event triggered when converting a soul at the Altar of Credence.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkConvertDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when installing an integration cog onto an APC.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class InstallIntegrationCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when prying an integration cog off an APC.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class PryIntegrationCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when dismantling a wall gear from a station bulkhead.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class DisassembleWallGearDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when winding up and activating an inactive cogscarab.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class WindUpCogscarabDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when manifesting the Heart of Ratvar upon the primary altar.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SummonHeartOnAltarDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when breaking a celestial seal on the Heart of Ratvar.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BreakSealDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Raised when Ratvar is successfully summoned onto the station.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkRatvarSummonedEvent(EntityCoordinates Coordinates);

/// <summary>
/// Event raised to query whether Ratvar has risen and the final stage is active.
/// </summary>
[ByRefEvent]
public record struct IsRatvarRisenEvent(bool HasRisen);
