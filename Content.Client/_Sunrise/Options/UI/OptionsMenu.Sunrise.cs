// ReSharper disable once CheckNamespace
namespace Content.Client.Options.UI;

public sealed partial class OptionsMenu
{
    // Обновляем только графику, чтобы не сбросить правки на остальных вкладках.
    internal void ReloadGraphicsOptions()
    {
        GraphicsTab.Control.ReloadValues();
    }
}
