using Content.Shared.FixedPoint;

namespace Content.Server._Sunrise.BloodCult.Items.Components;

[RegisterComponent]
public sealed partial class BloodBoltBarrageComponent : Component
{
    /// <summary>Фактическая стоимость призыва и число снарядов на момент оплаты.</summary>
    public FixedPoint2 PaidCost;
    public int InitialCount;
}
