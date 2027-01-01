using Content.Client._Sunrise.Popups;
namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    // Речь, шёпот и LOOC остаются в чате. Учитываем их фактические границы над персонажем.
    internal void ReserveSpeechBubbles(SunrisePopupPlacement placement)
    {
        foreach (var bubbles in _activeSpeechBubbles.Values)
        {
            foreach (var bubble in bubbles)
            {
                if (bubble.VisibleInTree && bubble.Modulate.A > 0 && bubble.PixelHeight > 0)
                    placement.Reserve((UIBox2)bubble.GlobalPixelRect);
            }
        }
    }
}
