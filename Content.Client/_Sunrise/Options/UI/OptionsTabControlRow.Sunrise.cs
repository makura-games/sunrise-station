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

public sealed partial class OptionSliderFloatCVar
{
    internal bool CompareWithinSliderRange { get; set; }

    protected override bool IsValueEqual(float a, float b)
    {
        // Старые значения выше предела не должны включать «Применить» при открытии окна.
        if (CompareWithinSliderRange)
            b = Math.Clamp(b, _slider.Slider.MinValue * Scale, _slider.Slider.MaxValue * Scale);

        return base.IsValueEqual(a, b);
    }
}
