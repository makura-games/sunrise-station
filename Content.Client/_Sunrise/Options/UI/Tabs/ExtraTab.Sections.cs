namespace Content.Client._Sunrise.Options.UI.Tabs;

public sealed partial class ExtraTab
{
    private readonly SettingsDependencies _dependencies = new();
    private readonly SunriseSettingsLayout _layout = new();

    private void InitializeSections()
    {
        SunriseControls.AddChild(new SunriseKeyRebindTab { VerticalExpand = true });
        Sidebar.Bind(SectionTabs,
            "ui-options-sunrise-general-lobby",
            "ui-options-sunrise-general-combat",
            "sunrise-popup-settings-title",
            "ui-options-sunrise-general-audio",
            "sunrise-settings-tts",
            "ui-options-sunrise-general-graphics",
            "ui-options-tab-controls");

        _dependencies.Add(() => TtsClientCheckBox.Pressed,
            TtsClientCheckBoxQueue,
            TtsRadioGhostCheckBox,
            SliderTts,
            SliderTtsRadio,
            SliderTtsAnnounce);
        _dependencies.Add(() => EnhancedPopups.Pressed || EnhancedDamagePopups.Pressed || EnhancedEmotePopups.Pressed,
            PopupTheme,
            PopupOpacity,
            PopupDuration,
            PopupAnimations,
            PopupAvoidOverlap);
        _dependencies.Add(() => EnhancedPopups.Pressed || EnhancedEmotePopups.Pressed, PopupScale);
        _dependencies.Add(() => EnhancedDamagePopups.Pressed, PopupNumberScale, PopupIcons);
        _dependencies.Add(() => DamageOverlayEnableCheckBox.Pressed,
            DamageOverlaySelfCheckBox,
            DamageOverlayStructuresCheckBox,
            PopupHealing,
            PopupFractions);
        Control.OptionsUpdated += UpdateDependencies;
    }

    /// <summary>
    /// Восстанавливает сохранённые значения и сразу пересчитывает доступность дочерних настроек.
    /// </summary>
    public void ReloadValues()
    {
        RefreshLobbyBackgroundOptions();
        Control.ReloadValues();
    }

    private void UpdateDependencies()
    {
        _dependencies.Update();
        LightBloomOptions.Visible = LightBloomEnabledCheckBox.Pressed;
        GlobalIlluminationOptions.Visible = GlobalIlluminationCheckBox.Pressed;
        foreach (var (toggle, strength) in _postProcessToggles)
            strength.Visible = toggle.Pressed;

        _layout.UpdateToolTips();
        var type = (string?) DropDownLobbyBackgroundType.Button.SelectedMetadata ?? LobbyBackgroundRandom;
        if (_visibleBackgroundType == type)
            return;
        _visibleBackgroundType = type;
        OnLobbyBackgroundTypeChanged(type);
    }

    private string? _visibleBackgroundType;
}
