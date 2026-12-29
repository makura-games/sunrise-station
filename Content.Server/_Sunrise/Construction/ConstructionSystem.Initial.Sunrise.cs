using Content.Shared._Sunrise.RadialConstruction;

// ReSharper disable once CheckNamespace
namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private RadialConstructionSystem _radialConstruction = default!;
}
