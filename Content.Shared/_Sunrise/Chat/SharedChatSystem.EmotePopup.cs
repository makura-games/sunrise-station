// ReSharper disable CheckNamespace
namespace Content.Shared.Chat;

public abstract partial class SharedChatSystem
{
    /// <summary>
    /// Показывает всплывающее сообщение эмоции (<see cref="Prototypes.EmotePrototype.PopupMessages"/>)
    /// без записи в лог чата.
    /// </summary>
    protected virtual void ShowEmotePopup(EntityUid source, string action)
    {
    }
}
