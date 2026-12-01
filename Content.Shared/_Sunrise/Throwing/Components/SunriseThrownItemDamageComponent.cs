using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Throwing.Components;

/// <summary>
///     Sunrise-Edit: component for size-based throwing damage and effects.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SunriseThrownItemDamageComponent : Component
{
    /// <summary>Завершает бросок при ударе и оставляет отскок физическому решателю без сдвига или повторного броска.</summary>
    [DataField, AutoNetworkedField]
    public bool UsePhysicsBounce;

    [DataField("damageTypes"), AutoNetworkedField]
    public DamageSpecifier DamageTypes = new();

    [DataField, AutoNetworkedField]
    public bool IgnoreResistances = false;

    [DataField, AutoNetworkedField]
    public float WeightMultiplier = 1.0f;

    [DataField, AutoNetworkedField]
    public int KnockdownWeightThreshold = 16;

    [DataField, AutoNetworkedField]
    public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(0.5f);

    [DataField, AutoNetworkedField]
    public int StructureDamageWeightThreshold = 8;

    [DataField, AutoNetworkedField]
    public float? OriginalLinearDamping;
}
