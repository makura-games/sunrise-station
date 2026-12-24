// ReSharper disable CheckNamespace
namespace Content.Shared.Maps;

/// <summary>
/// Расширение определения тайла для отображения на навигационной карте.
/// </summary>
public sealed partial class ContentTileDefinition
{
    /// <summary>
    /// Определяет, должен ли тайл отображаться как стена на навигационной карте станции.
    /// </summary>
    [DataField]
    public bool AppearsAsWallOnNavMap { get; private set; }
}
