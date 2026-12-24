using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.Salvage.JobBoard;

public sealed partial class SalvageJobsDataComponent
{
    [ViewVariables]
    public int? DebugRankIndex;

    [ViewVariables]
    public HashSet<ProtoId<CargoMarketPrototype>>? DebugOriginalRankMarkets;
}
