namespace Content.Client.Options.UI;

public sealed partial class OptionsTabControlRow
{
    internal event Action? OptionsUpdated;

    /// <summary>
    /// Пересчитывает кнопки после обновления доступных значений без пользовательского изменения.
    /// </summary>
    public void RefreshButtonState()
    {
        UpdateButtonState();
    }
}
