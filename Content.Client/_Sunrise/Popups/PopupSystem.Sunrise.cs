using Content.Shared._Sunrise.Popups;

namespace Content.Client.Popups;

public sealed partial class PopupSystem
{
    [SubscribeNetworkEvent]
    private void OnLegacyDamagePopup(SunriseLegacyDamagePopupEvent ev)
    {
        PopupInternal(SunriseLegacyDamagePopupEvent.Format(ev.Amount), ev.Type,
            GetCoordinates(ev.Coordinates), null, false, useDefaultStyle: true);
    }
}
