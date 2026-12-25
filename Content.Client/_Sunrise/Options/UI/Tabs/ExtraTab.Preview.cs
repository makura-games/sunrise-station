using Content.Client._Sunrise.Popups;
using Content.Client._Sunrise.TTS;
using Content.Client.Audio;
using Content.Client.Lobby;
using Content.Client.Options.UI;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI.Tabs;

public sealed partial class ExtraTab
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;

    private readonly Dictionary<Control, (BoxContainer Slot, Action<BoxContainer> Build)> _previews = new();
    private BoxContainer? _activeSlot;
    private Action? _refreshPreview;

    private TTSSystem? _ttsPreview;
    private Slider? _sampleSlider;
    private readonly List<(TtsSampleButton Test, Slider Volume)> _sampleControls = new();

    private void InitializePreviews()
    {
        _previews.Add(DamagePage, (DamageSlot, slot => AddPopupPreview(slot, true)));
        _previews.Add(PopupPage, (PopupSlot, slot => AddPopupPreview(slot, false)));
        _previews.Add(GraphicsPage, (GraphicsSlot, AddLightPreview));
        _previews.Add(ChatPage, (ChatSlot, AddChatPreview));
        AddSampleButton(SliderTts, TtsSampleSource.Voice);
        AddSampleButton(SliderTtsRadio, TtsSampleSource.Radio);
        AddSampleButton(SliderTtsAnnounce, TtsSampleSource.Announcement);
        SectionTabs.OnTabChanged += _ => UpdatePreviewPage();
    }

    private void UpdatePreviewPage()
    {
        ClearPreview();
        if (!VisibleInTree || !_entities.TrySystem<SettingsPreviewSystem>(out _))
            return;

        if (SectionTabs.GetChild(SectionTabs.CurrentTab) == TtsPage && _entities.TrySystem<TTSSystem>(out var tts))
        {
            _ttsPreview = tts;
            foreach (var (test, _) in _sampleControls)
                test.Visible = true;
            _refreshPreview = RefreshSamples;
            RefreshSamples();
            return;
        }

        if (!_previews.TryGetValue(SectionTabs.GetChild(SectionTabs.CurrentTab), out var page))
            return;

        _activeSlot = page.Slot;
        _activeSlot.Visible = true;
        _activeSlot.AddChild(new BoxContainer
        {
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("sunrise-settings-sample"),
                    StyleClasses = { "LabelKeyText" },
                    HorizontalExpand = true,
                },
            },
        });

        page.Build(_activeSlot);
        _refreshPreview?.Invoke();
    }

    private void AddLightPreview(BoxContainer slot)
    {
        var scene = new SettingsWorldPreview(_entities, null);
        slot.AddChild(scene);
        _refreshPreview = () => scene.SetBloom(
            LightBloomEnabledCheckBox.Pressed ? LightBloomStrengthSlider.Slider.Value : 0f,
            LightBloomThresholdSlider.Slider.Value,
            LightBloomRadiusSlider.Slider.Value);
    }

    private void AddChatPreview(BoxContainer slot)
    {
        var chat = new ChatPreview(_entities);
        // Подложка отдельной панели чата из SeparatedChatGameScreen.
        slot.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat(Color.FromHex("#2B2C3B")),
            Children = { chat },
        });
        _refreshPreview = () => chat.UpdateIcons(ChatIconsEnableCheckBox.Pressed, ChatPointingVisualsEnableCheckBox.Pressed);
    }

    private SettingsWorldPreview CreateCharacterScene(bool damage)
    {
        var profile = _preferences.Preferences?.SelectedCharacter as HumanoidCharacterProfile
            ?? HumanoidCharacterProfile.DefaultWithSpecies();
        return new SettingsWorldPreview(_entities, profile, damage);
    }

    private void AddPopupPreview(BoxContainer slot, bool damage)
    {
        var preview = new PopupPreview(CreateCharacterScene(damage));
        slot.AddChild(preview);

        var check = new Button { Name = "PlayPreview", MinWidth = 144, Text = Loc.GetString("sunrise-settings-preview") };
        check.OnPressed += _ => PlayPopupPreview(preview, damage);
        slot.GetChild(0).AddChild(check);
        _refreshPreview = () => check.Disabled = damage && !DamageOverlayEnableCheckBox.Pressed;
    }

    private void PlayPopupPreview(PopupPreview preview, bool damage)
    {
        var page = damage ? DamagePage : PopupPage;
        page.VScroll = 0;

        // Читаем черновые значения прямо из формы, не меняя клиентские настройки.
        if (damage)
        {
            preview.PlayDamage(new SunrisePopupSettings(_cfg)
            {
                DamageTheme = DamageTheme.Button.SelectedMetadata is "minimal" ? SunrisePopupTheme.Minimal : SunrisePopupTheme.Pixel,
                EnhancedDamage = EnhancedDamagePopups.Pressed,
                NumberScale = PopupNumberScale.Slider.Value,
                DamageDuration = DamageDuration.Slider.Value,
                DamageOpacity = DamageOpacity.Slider.Value,
                Icons = PopupIcons.Pressed,
                DamageAnimations = DamageAnimations.Pressed,
                DamageAvoidOverlap = DamageAvoidOverlap.Pressed,
                Healing = PopupHealing.Pressed,
                Fractions = PopupFractions.Pressed,
            }, DamageOverlaySelfCheckBox.Pressed, DamageOverlayStructuresCheckBox.Pressed);
            return;
        }

        preview.PlayText(new SunrisePopupSettings(_cfg)
        {
            Theme = PopupTheme.Button.SelectedMetadata is "minimal" ? SunrisePopupTheme.Minimal : SunrisePopupTheme.Pixel,
            EnhancedText = EnhancedPopups.Pressed,
            EnhancedEmotes = EnhancedEmotePopups.Pressed,
            TextScale = PopupScale.Slider.Value,
            Duration = PopupDuration.Slider.Value,
            Opacity = PopupOpacity.Slider.Value,
            Animations = PopupAnimations.Pressed,
            AvoidOverlap = PopupAvoidOverlap.Pressed,
        });
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        UpdatePreviewPage();
    }

    private void AddSampleButton(OptionSlider option, TtsSampleSource source)
    {
        var test = new TtsSampleButton
        {
            Name = $"Tts{source}Test",
            MinWidth = 160,
            Text = Loc.GetString("sunrise-settings-preview"),
            Visible = false,
        };
        test.OnPressed += _ => PlaySample(source, option.Slider);
        option.ValueLabel.Parent!.AddChild(test);
        _sampleControls.Add((test, option.Slider));
    }

    private void PlaySample(TtsSampleSource source, Slider slider)
    {
        if (_ttsPreview == null || _ttsPreview.SampleCooldownSeconds > 0 || !TtsClientCheckBox.Pressed || slider.Value <= 0)
            return;

        _sampleSlider = slider;
        var profile = _preferences.Preferences?.SelectedCharacter as HumanoidCharacterProfile;
        TtsSampleStatus.Visible = false;
        _ttsPreview.RequestSample(source, profile?.TtsVoice.Id ?? "Hanson", slider.Value * ContentAudioSystem.TtsMultiplier, success =>
        {
            TtsSampleStatus.Visible = !success;
            if (!success)
                TtsSampleStatus.Text = Loc.GetString("sunrise-settings-tts-unavailable");
        });
    }

    private void RefreshSamples()
    {
        var enabled = TtsClientCheckBox.Pressed;
        foreach (var (test, volume) in _sampleControls)
            test.Available = enabled && volume.Value > 0;

        if (_sampleSlider == null)
            return;

        if (!enabled || _sampleSlider.Value <= 0)
            StopSample();
        else
            _ttsPreview?.SetSampleGain(_sampleSlider.Value * ContentAudioSystem.TtsMultiplier);
    }

    private void StopSample()
    {
        _ttsPreview?.StopSample();
        _sampleSlider = null;
        TtsSampleStatus.Visible = false;
    }

    private void ClearPreview()
    {
        _refreshPreview = null;
        if (_ttsPreview != null)
        {
            StopSample();
            _ttsPreview = null;
            foreach (var (test, _) in _sampleControls)
                test.Visible = false;
        }

        if (_activeSlot == null)
            return;

        _activeSlot.RemoveAllChildren();
        _activeSlot.Visible = false;
        _activeSlot = null;
    }
}
