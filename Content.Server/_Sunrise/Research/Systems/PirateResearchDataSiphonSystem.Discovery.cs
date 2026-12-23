using System.Numerics;
using Content.Server._Sunrise.Research.Components;
using Content.Server.Chat.Systems;
using Content.Server.Pinpointer;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Research.Systems;

public sealed partial class PirateResearchDataSiphonSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private const float PositionEpsilon = 0.01f;
    private const string RadarPingPrototype = "SunrisePirateResearchDataSiphonRadarPing";

    private static readonly SoundSpecifier ActivationSound =
        new SoundPathSpecifier("/Audio/Ambience/Antag/pirate_start.ogg", AudioParams.Default.WithVolume(-6f));
    private static readonly SoundSpecifier RadarPingSound =
        new SoundPathSpecifier("/Audio/Effects/Shuttle/radar_ping.ogg");

    private void AnnounceActivationIfMoved(Entity<PirateResearchDataSiphonComponent> siphon)
    {
        _audio.PlayGlobal(ActivationSound, Filter.Broadcast(), true);
        var coordinates = _transform.GetMapCoordinates(siphon);
        if (IsSamePosition(siphon.Comp.LastActivationAnnouncementPosition, coordinates))
            return;

        siphon.Comp.LastActivationAnnouncementPosition = coordinates;
        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(coordinates));
        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("pirate-research-data-siphon-activation-announcement", ("direction", location)),
            colorOverride: Color.Yellow);
    }

    private void AnnounceExactPositionIfNeeded(Entity<PirateResearchDataSiphonComponent> siphon, int credits, string? technology)
    {
        var coordinates = _transform.GetMapCoordinates(siphon);
        if (IsSamePosition(siphon.Comp.LastExactAnnouncementPosition, coordinates))
            return;

        siphon.Comp.LastExactAnnouncementPosition = coordinates;
        var message = technology == null
            ? Loc.GetString("pirate-research-data-siphon-exact-position-no-tech-announcement", ("credits", credits))
            : Loc.GetString("pirate-research-data-siphon-exact-position-announcement", ("credits", credits), ("technology", technology));
        _chat.DispatchGlobalAnnouncement(message, colorOverride: Color.Red);
    }

    private void CreateCyclePing(Entity<PirateResearchDataSiphonComponent> siphon)
    {
        _audio.PlayGlobal(RadarPingSound, Filter.Broadcast(), true);
        Spawn(RadarPingPrototype, Transform(siphon).Coordinates);
    }

    private static bool IsSamePosition(MapCoordinates? previous, MapCoordinates current)
    {
        return previous is { } position &&
               position.MapId == current.MapId &&
               Vector2.DistanceSquared(position.Position, current.Position) <=
               PositionEpsilon * PositionEpsilon;
    }
}
