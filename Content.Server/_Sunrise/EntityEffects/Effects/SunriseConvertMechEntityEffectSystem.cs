using Content.Server._Sunrise.Mech;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Mech.Components;

namespace Content.Server._Sunrise.EntityEffects.Effects;

public sealed partial class SunriseConvertMechEntityEffectSystem : ConversionEntityEffectSystem<MechComponent, SunriseConvertMech>
{
    [Dependency] private MechConversionSystem _conversion = default!;
    protected override bool TryConvert(Entity<MechComponent> entity, SunriseConvertMech effect, EntityUid? user)
        => _conversion.TryConvert((entity.Owner, entity.Comp), effect.Conversion);
}
