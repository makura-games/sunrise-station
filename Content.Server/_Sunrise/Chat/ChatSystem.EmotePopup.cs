using Content.Shared._Sunrise.Popups;
using Robust.Shared.Player;

// ReSharper disable CheckNamespace
namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <inheritdoc />
    protected override void ShowEmotePopup(EntityUid source, string action)
    {
        RaiseNetworkEvent(
            new SunriseEmotePopupEvent(GetNetEntity(source), action),
            Filter.Pvs(source, entityManager: EntityManager));
    }
}
