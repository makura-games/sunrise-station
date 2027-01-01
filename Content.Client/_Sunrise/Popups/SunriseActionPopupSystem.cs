using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using System.Numerics;
using Content.Client.Popups;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Popups;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Popups;

public sealed partial class SunriseActionPopupSystem : EntitySystem
{
    [Dependency] private SunrisePopupSystem _world = default!;
    [Dependency] private PopupSystem _popups = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private SunrisePopupPresenter _presenter = default!;
    private const int GroupLimit = 128;
    internal const float AppearanceTime = 0.14f;
    internal const float ActionLifetime = 4f;
    private readonly List<PopupSystem.WorldPopupLabel> _actions = new();
    internal IReadOnlyList<PopupSystem.WorldPopupLabel> Actions => _actions;

    public override void Initialize()
    {
        base.Initialize();
        InitializeSettings();
        SubscribeNetworkEvent<SunriseEmotePopupEvent>(OnEmotePopup);
        _presenter = new SunrisePopupPresenter(this, _world, _popups, _resources);
        _world.Register(_presenter);
        _popups.Presenter = Settings.EnhancedText ? _presenter : null;
    }

    public override void Shutdown()
    {
        _popups.Presenter = null;
        _world.Layers.Remove(_presenter);
        ClearActions();
        base.Shutdown();
    }

    internal void ClearActions() => _actions.Clear();

    private void OnEmotePopup(SunriseEmotePopupEvent message)
    {
        if (!TryGetEntity(message.Source, out var source) || TerminatingOrDeleted(source.Value))
            return;

        _ui.GetUIController<ChatUIController>().ShowEmoteAction(source.Value, message.Message);
    }

    internal bool TryAddAction(EntityUid sender, string wrappedMessage, int cap)
    {
        if (!Settings.EnhancedEmotes || TerminatingOrDeleted(sender))
            return false;

        // В сообщении уже есть отображаемое имя персонажа. Разметка предназначена для RichTextLabel.
        var text = FormattedMessage.RemoveMarkupPermissive(wrappedMessage);
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var count = 0;
        for (var i = _actions.Count - 1; i >= 0; i--)
        {
            var action = _actions[i];
            if (action.Source != sender)
                continue;

            if (action.Text == text || ++count >= cap)
                _actions.RemoveAt(i);
        }

        if (_actions.Count >= GroupLimit)
            _actions.RemoveAt(0);

        _actions.Add(new PopupSystem.WorldPopupLabel(new EntityCoordinates(sender, Vector2.Zero))
        {
            Source = sender,
            Text = text,
        });
        return true;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        for (var i = _actions.Count - 1; i >= 0; i--)
        {
            var action = _actions[i];
            action.TotalTime += frameTime / Settings.Duration;
            if (action.TotalTime >= ActionLifetime || TerminatingOrDeleted(action.InitialPos.EntityId))
                _actions.RemoveAt(i);
        }
    }
}
