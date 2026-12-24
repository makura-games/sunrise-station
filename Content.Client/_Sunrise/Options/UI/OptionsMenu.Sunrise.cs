// ReSharper disable once CheckNamespace
namespace Content.Client.Options.UI;

public sealed partial class OptionsMenu
{
    // Пресет графики лежит в окне настроек Sunrise, но меняет и опции этой вкладки.
    public void RememberGraphicsOptions()
    {
        GraphicsTab.Control.RememberUnedited();
    }

    // Обновляем только графику, чтобы не сбросить правки на остальных вкладках.
    internal void ReloadGraphicsOptions()
    {
        GraphicsTab.Control.ReloadUnedited();
    }
}
