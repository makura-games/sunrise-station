using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI.Tabs;

public sealed partial class ExtraTab
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly Dictionary<Control, (BoxContainer Slot, Action<BoxContainer> Build)> _previews = new();
    private BoxContainer? _activeSlot;
    private Action? _refreshPreview;

    private void InitializePreviews()
    {
        _previews.Add(GraphicsPage, (GraphicsSlot, AddLightPreview));
        _previews.Add(ChatPage, (ChatSlot, AddChatPreview));
        SectionTabs.OnTabChanged += _ => UpdatePreviewPage();
    }

    private void UpdatePreviewPage()
    {
        ClearPreview();
        if (!VisibleInTree || !_entities.TrySystem<SettingsPreviewSystem>(out _))
            return;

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
        var scene = new SettingsWorldPreview(_entities);
        slot.AddChild(scene);
        _refreshPreview = () => scene.SetStrength(LightBloomEnabledCheckBox.Pressed
            ? LightBloomStrengthSlider.Slider.Value : 0f);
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

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        UpdatePreviewPage();
    }

    private void ClearPreview()
    {
        _refreshPreview = null;
        if (_activeSlot == null)
            return;

        _activeSlot.RemoveAllChildren();
        _activeSlot.Visible = false;
        _activeSlot = null;
    }
}
