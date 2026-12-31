#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

public sealed partial class ParallaxLayerConfig
{
    /// <summary>
    /// Растягивает слой на весь viewport без параллакс-сдвига. Нужен экранным эффектам неба:
    /// метеорным потокам, вспышкам, сияниям. UI-рендеры лобби рисуют такой слой как обычный.
    /// </summary>
    [DataField]
    public bool Fullscreen { get; set; }
}
