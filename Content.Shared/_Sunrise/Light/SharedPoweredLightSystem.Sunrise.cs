using Content.Shared._Sunrise.Light;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Light.EntitySystems;

public abstract partial class SharedPoweredLightSystem
{
    private Color GetSunriseLightColor(EntityUid uid, Color color)
    {
        var ev = new SunriseLightColorEvent(color);
        RaiseLocalEvent(uid, ref ev);
        return ev.Color;
    }
}
