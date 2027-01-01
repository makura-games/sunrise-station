using Content.Shared.Chemistry.Reagent;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Metabolism;

public sealed partial class MetabolizerSystem
{
    private readonly List<ReagentQuantity> _reagentBuffer = new();
}
