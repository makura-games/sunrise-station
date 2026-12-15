using Content.Client.Options.UI;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Выпадающий список пресета графики. По кнопке «Применить» записывает CVar выбранного уровня из
/// <see cref="GraphicsQualityPresets"/>, включая те, что лежат на других вкладках или не выведены в меню.
/// </summary>
/// <remarks>
/// Добавлять в <see cref="OptionsTabControlRow"/> последним: тогда пресет сохраняется после остальных опций
/// вкладки и перекрывает их, а <see cref="Reloaded"/> срабатывает, когда контролы уже обновлены.
/// </remarks>
public sealed class GraphicsPresetOption : BaseOption
{
    private readonly IConfigurationManager _cfg;
    private readonly OptionDropDown _dropDown;

    // Уровень, которому соответствуют сохранённые CVar.
    private GraphicsQualityLevel _saved;
    private bool _applying;

    /// <summary>
    /// Вызывается после записи CVar пресета, чтобы вкладки перечитали свои значения.
    /// </summary>
    public event Action? Applied;

    /// <summary>
    /// Вызывается после загрузки или сброса значений вкладки.
    /// </summary>
    public event Action? Reloaded;

    public GraphicsPresetOption(
        OptionsTabControlRow controller,
        IConfigurationManager cfg,
        OptionDropDown dropDown,
        ILocalizationManager loc)
        : base(controller)
    {
        _cfg = cfg;
        _dropDown = dropDown;

        for (var level = GraphicsQualityLevel.Low; level <= GraphicsQualityLevel.Custom; level++)
        {
            var key = $"ui-options-graphics-preset-{level.ToString().ToLowerInvariant()}";
            dropDown.Button.AddItem(loc.GetString(key), (int) level);
        }

        dropDown.Button.OnItemSelected += args =>
        {
            dropDown.Button.SelectId(args.Id);
            ValueChanged();
        };
    }

    private GraphicsQualityLevel Selected => (GraphicsQualityLevel) _dropDown.Button.SelectedId;

    /// <summary>
    /// Начинает следить за CVar пресетов, чтобы список показывал «Своё» после ручных изменений.
    /// </summary>
    public void Subscribe()
    {
        _cfg.OnCVarValueChanged += OnCVarValueChanged;
        RefreshIfNotEdited();
    }

    public void Unsubscribe()
    {
        _cfg.OnCVarValueChanged -= OnCVarValueChanged;
    }

    public override void LoadValue()
    {
        _saved = GraphicsQualityPresets.FindLevel(_cfg);
        _dropDown.Button.SelectId((int) _saved);
        Reloaded?.Invoke();
    }

    public override void SaveValue()
    {
        var level = Selected;
        if (level == GraphicsQualityLevel.Custom)
            return;

        _applying = true;
        try
        {
            GraphicsQualityPresets.Apply(_cfg, level);
        }
        finally
        {
            _applying = false;
        }

        _saved = level;
        Applied?.Invoke();
    }

    public override void ResetToDefault()
    {
        _dropDown.Button.SelectId((int) GraphicsQualityPresets.DefaultLevel);
        Reloaded?.Invoke();
    }

    public override bool IsModified()
    {
        return Selected != _saved;
    }

    public override bool IsModifiedFromDefault()
    {
        return Selected != GraphicsQualityPresets.DefaultLevel;
    }

    private void OnCVarValueChanged(CVarChangeInfo info)
    {
        if (!_applying && GraphicsQualityPresets.Tracks(info.Name))
            RefreshIfNotEdited();
    }

    private void RefreshIfNotEdited()
    {
        // Выбранный, но ещё не применённый пресет не трогаем.
        if (Selected != _saved)
            return;

        _saved = GraphicsQualityPresets.FindLevel(_cfg);
        _dropDown.Button.SelectId((int) _saved);
        ValueChanged();
    }
}
