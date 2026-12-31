using System.Numerics;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

public sealed partial class ParallaxLayerConfig
{
    /// <summary>
    /// Наибольшее смещение нетайлового слоя в метрах, которое выбирается по seed раунда.
    /// Объекты неба оказываются в разных местах от раунда к раунду. В лобби не применяется.
    /// </summary>
    [DataField]
    public Vector2 SeedJitter { get; set; }

    /// <summary>
    /// Наибольший сдвиг оттенка процедурного слоя в градусах, который выбирается по seed раунда.
    /// </summary>
    [DataField]
    public float HueJitter { get; set; }
}
