using Content.Shared._Sunrise.Light;

// ReSharper disable once CheckNamespace
namespace Content.Server.Light.EntitySystems;

public sealed partial class EmergencyLightSystem
{
    private Color GetSunriseLightColor(EntityUid uid, Color color)
    {
        var ev = new SunriseLightColorEvent(color);
        RaiseLocalEvent(uid, ref ev);
        return ev.Color;
    }
}
