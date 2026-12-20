// ReSharper disable once CheckNamespace
namespace Content.Client.IconSmoothing;

public sealed partial class IconSmoothComponent
{
    /// <summary>Соседние оси в координатах грида, вычисленные штатным сглаживанием.</summary>
    internal (bool Vertical, bool Horizontal) NeighborAxes;
}
