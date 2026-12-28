// ReSharper disable once CheckNamespace
namespace Content.Shared._Sunrise.RadialConstruction;

public sealed partial class RadialStructureRecipePrototype
{
    /// <summary>Требуется свободная культовая область.</summary>
    [DataField]
    public bool RequiresFreeClockworkArea = false;

    /// <summary>Запрещает строительство когскарабеем.</summary>
    [DataField]
    public bool BlockCogscarabBuilder = false;
}
