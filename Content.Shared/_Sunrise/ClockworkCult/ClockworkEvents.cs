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
/// DoAfter event triggered when slicing open an APC cover using an integration cog (stage 1).
/// </summary>
[Serializable, NetSerializable]
public sealed partial class OpenApcCoverCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when installing an integration cog onto an open APC (stage 2).
/// </summary>
[Serializable, NetSerializable]
public sealed partial class InstallIntegrationCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when prying an integration cog off an APC.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class PryIntegrationCogDoAfterEvent : SimpleDoAfterEvent;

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
/// DoAfter event triggered when capturing a soul into a soul vessel.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SoulVesselCaptureDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when exorcising a soul vessel with a Bible.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SoulVesselExorcismDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event triggered when a clockwork golem repairs itself with brass.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkGolemHealDoAfterEvent : SimpleDoAfterEvent;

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
