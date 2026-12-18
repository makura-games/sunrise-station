using Content.Shared.Store.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.Store.Systems;

public sealed partial class StoreSystem
{
    /// <summary>
    /// Открывает или закрывает интерфейс удалённого магазина для гарнитуры.
    /// </summary>
    public void ToggleSunriseHeadsetUplinkUi(EntityUid user, EntityUid headset, RemoteStoreComponent remoteStore)
    {
        if (GetRemoteStore((headset, remoteStore)) is not { } store)
            return;

        ToggleUi(user, store, store.Comp, headset, remoteStore);
    }
}
