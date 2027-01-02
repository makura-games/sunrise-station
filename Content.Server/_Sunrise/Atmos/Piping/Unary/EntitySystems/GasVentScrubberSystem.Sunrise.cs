using Content.Shared.Atmos;

// ReSharper disable once CheckNamespace
namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

public sealed partial class GasVentScrubberSystem
{
    private static bool HasFilteredGas(GasMixture tile, HashSet<Gas> filterGases)
    {
        foreach (var gas in filterGases)
        {
            if (tile.GetMoles(gas) > 0f)
                return true;
        }

        return false;
    }
}
