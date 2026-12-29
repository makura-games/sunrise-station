namespace Content.Client.Options.UI;

public sealed partial class OptionsTabControlRow
{
    private readonly List<BaseOption> _unedited = new();

    internal event Action? OptionsUpdated;

    /// <summary>
    /// Пересчитывает кнопки после обновления доступных значений без пользовательского изменения.
    /// </summary>
    public void RefreshButtonState()
    {
        UpdateButtonState();
    }

    /// <summary>
    /// Запоминает опции без несохранённых правок. Вызывать до того, как настройки изменятся в обход этой вкладки.
    /// </summary>
    public void RememberUnedited()
    {
        _unedited.Clear();
        foreach (var option in _options)
        {
            if (!option.IsModified())
                _unedited.Add(option);
        }
    }

    /// <summary>
    /// Перечитывает запомненные опции. Несохранённые правки игрока остаются на месте.
    /// </summary>
    public void ReloadUnedited()
    {
        foreach (var option in _unedited)
        {
            option.LoadValue();
        }

        _unedited.Clear();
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
