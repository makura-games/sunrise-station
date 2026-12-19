using Content.Shared._Sunrise.Effects;

namespace Content.Shared._Sunrise.Light;

public sealed partial class SunriseLightColorSystem : EntitySystem
{
    [Dependency] private SharedPointLightSystem _light = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseLightColorComponent, SunriseLightColorEvent>(OnColor);
        SubscribeLocalEvent<SunriseLightColorComponent, PointLightToggleEvent>(OnToggle);
    }

    private void OnColor(Entity<SunriseLightColorComponent> ent, ref SunriseLightColorEvent args)
        => args.Color = ent.Comp.Color;

    private void OnToggle(EntityUid uid, SunriseLightColorComponent component, PointLightToggleEvent args)
        => _light.SetColor(uid, component.Color);
}
