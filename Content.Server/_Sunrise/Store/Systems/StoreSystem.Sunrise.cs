using Content.Shared.Store;
using Content.Shared.Store.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.Store.Systems;

public sealed partial class StoreSystem
{
    /// <summary>
    /// Открывает интерфейс удалённого магазина для гарнитуры.
    /// </summary>
    public void OpenSunriseHeadsetUplinkUi(EntityUid user, EntityUid headset, RemoteStoreComponent remoteStore)
    {
        if (GetRemoteStore((headset, remoteStore)) is not { } store)
            return;

        if (!UI.IsUiOpen(headset, StoreUiKey.Key, user))
        {
            ToggleUi(user, store, store.Comp, headset, remoteStore);
        }
    }

    /// <summary>
    /// Закрывает интерфейс удалённого магазина гарнитуры у указанного пользователя.
    /// </summary>
    public void CloseSunriseHeadsetUplinkUi(EntityUid user, EntityUid headset)
    {
        UI.CloseUi(headset, StoreUiKey.Key, user);
    }
}
