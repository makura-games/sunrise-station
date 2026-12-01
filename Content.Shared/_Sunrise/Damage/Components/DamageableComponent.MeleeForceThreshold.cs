using Content.Shared.FixedPoint;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Damage.Components;

public sealed partial class DamageableComponent
{
    /// <summary>
    /// Порог силы ближнего боя: для предметов удар блокируется при силе меньше порога,
    /// для врождённых атак — при силе меньше или равной порогу. Ноль отключает правило.
    /// </summary>
    [DataField]
    public FixedPoint2 MeleeForceThreshold = FixedPoint2.Zero;
}
