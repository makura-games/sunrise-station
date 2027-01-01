using Content.Shared.Maps;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    private bool TryLoadGameMapSunrise(GameMapPrototype proto, out MapId mapId)
    {
        mapId = MapId.Nullspace;
        try
        {
            LoadGameMap(proto, out mapId);
            return true;
        }
        catch (Exception e)
        {
            if (mapId != MapId.Nullspace && _map.MapExists(mapId))
                _map.DeleteMap(mapId);

            if (!_startingRound)
            {
                _sawmill.Error($"Exception caught while preloading maps! Restarting round...\n{e}");
                RestartRound();
                return false;
            }

            throw;
        }
    }
}
