namespace Content.Server._Sunrise.MapMarkers;

/// <summary>
/// Метка сущности на картах станции. Ставится и снимается через <see cref="MapMarkerSystem"/>.
/// </summary>
[RegisterComponent, Access(typeof(MapMarkerSystem))]
public sealed partial class MapMarkerComponent : Component
{
    /// <summary>
    /// Подпись метки, уже переведённая.
    /// </summary>
    [ViewVariables]
    public string Text = string.Empty;

    /// <summary>
    /// Цвет точки и подписи.
    /// </summary>
    [ViewVariables]
    public Color Color = Color.White;
}
