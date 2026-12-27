using Content.Server._Sunrise.StationEvents.Systems;

namespace Content.Server.Storage.EntitySystems;

public sealed partial class BluespaceLockerSystem
{
    [Dependency] private PirateStationEventProtectionSystem _sunriseEventProtection = default!;
}
