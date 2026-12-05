using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Content.Shared.EntityEffects;
using Content.Shared._Sunrise.Mech;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Общая серверная обработка целей базовой реконструкции Осколка и Сердца.
/// </summary>
public sealed class ClockworkReconstructionEvent(
    EntityCoordinates center,
    float radius,
    EntityUid source,
    ProtoId<EntityEffectPrototype> humanoidPenalty,
    ProtoId<MechConversionPrototype>? mechConversion = null) : EntityEventArgs
{
    public readonly EntityCoordinates Center = center;
    public readonly float Radius = radius;
    public readonly EntityUid Source = source;
    public readonly ProtoId<EntityEffectPrototype> HumanoidPenalty = humanoidPenalty;
    public readonly ProtoId<MechConversionPrototype>? MechConversion = mechConversion;
}
