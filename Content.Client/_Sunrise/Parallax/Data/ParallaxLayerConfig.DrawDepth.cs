#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

public sealed partial class ParallaxLayerConfig
{
    /// <summary>
    /// Порядок отрисовки вместе с эффектами неба. Большая глубина рисуется ближе к наблюдателю.
    /// При равной глубине сохраняется порядок слоёв в YAML, затем рисуются эффекты.
    /// </summary>
    [DataField]
    public int DrawDepth { get; set; }
}
