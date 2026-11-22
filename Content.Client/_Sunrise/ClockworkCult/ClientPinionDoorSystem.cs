using Content.Shared._Sunrise.ClockworkCult.Systems;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Client-side concrete registration of <see cref="SharedPinionDoorSystem"/> so predicted door opening
/// is cancelled for non-cultists before any opening animation starts.
/// </summary>
public sealed class ClientPinionDoorSystem : SharedPinionDoorSystem;
