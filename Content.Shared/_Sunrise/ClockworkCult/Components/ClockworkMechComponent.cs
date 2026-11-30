using Content.Shared.FixedPoint;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Мех Ратвара: дополнительная броня и допуск только праведников.</summary>
[RegisterComponent]
public sealed partial class ClockworkMechComponent : Component
{
    /// <summary>Снижение положительного урона каждого типа.</summary>
    [DataField]
    public FixedPoint2 DamageReductionPerType = 10;
}
