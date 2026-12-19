using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;

/// <summary>Чары меча, расходующие заряд только при усилении кровотечения.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBloodshedComponent : Component
{
    [DataField(required: true)]
    public float Bleed;

    [DataField(required: true)]
    public FixedPoint2 BloodLoss;

    [DataField]
    public EntityEffect[] Effects = [];
}
