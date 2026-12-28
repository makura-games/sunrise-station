using System.Numerics;
using Content.Client.Popups;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Sunrise.Popups;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupSystem
{
    internal const float ActionLifetime = 4f;
    private readonly List<PopupSystem.WorldPopupLabel> _actions = new();
    internal IReadOnlyList<PopupSystem.WorldPopupLabel> Actions => _actions;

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

    private void UpdateActions(float frameTime)
    {
        for (var i = _actions.Count - 1; i >= 0; i--)
        {
            var action = _actions[i];
            action.TotalTime += frameTime / Settings.Duration;
            if (action.TotalTime >= ActionLifetime || TerminatingOrDeleted(action.InitialPos.EntityId))
                _actions.RemoveAt(i);
        }
    }
}
