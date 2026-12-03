using Content.Shared._Sunrise.Mech;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Обращает или ремонтирует мех по выбранному профилю.</summary>
public sealed partial class SunriseConvertMech : ConversionEntityEffect<SunriseConvertMech>
{
    [DataField(required: true)] public ProtoId<MechConversionPrototype> Conversion;
}
