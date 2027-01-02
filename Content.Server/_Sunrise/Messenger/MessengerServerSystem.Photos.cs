using Content.Server._Sunrise.CartridgeLoader.Cartridges;
using Content.Server._Sunrise.Photography;
using Content.Shared.CartridgeLoader;
using Content.Shared.DeviceNetwork.Components;
using Robust.Server.GameObjects;

namespace Content.Server._Sunrise.Messenger;

public sealed partial class MessengerServerSystem
{
    private void OnCanAddPhoto(Entity<MessengerServerComponent> ent, ref PhotoCanAddEvent args)
    {
        if (args.Source == PhotoSource.Message)
            args.Allowed = true;
    }

    private void OnPhotoAccess(Entity<MessengerServerComponent> ent, ref PhotoAccessEvent args)
    {
        if (args.Forward || args.Source != PhotoSource.Message || !TryComp<DeviceNetworkComponent>(ent, out var network))
            return;

        var user = args.User;
        var link = args.Link;
        foreach (var device in _photoGallery.EnumeratePdas(user))
        {
            if (!HasAccess(device))
                continue;
            args.Allowed = true;
            return;
        }

        bool HasAccess(EntityUid pda)
        {
            if (!TryComp<CartridgeLoaderComponent>(pda, out var loader) ||
                loader.ActiveProgram is not { } program ||
                !TryComp<MessengerCartridgeComponent>(program, out var messenger) ||
                !messenger.IsRegistered || messenger.ServerAddress != network.Address ||
                !EntityManager.System<UserInterfaceSystem>().IsUiOpen(pda, loader.UiKey, user) ||
                !TryComp<DeviceNetworkComponent>(pda, out var device) ||
                device.Address is not { } address || messenger.UserId != address ||
                !ent.Comp.OpenChats.TryGetValue(address, out var chat) || chat == null ||
                !ent.Comp.MessageHistory.TryGetValue(chat, out var history))
                return false;

            var message = history.Find(m => m.Photo == link);
            if (message == null)
                return false;
            if (message.GroupId is { } groupId)
                return ent.Comp.Groups.TryGetValue(groupId, out var group) && group.Members.Contains(address);

            return message.SenderId == address || message.RecipientId == address;
        }
    }
}
