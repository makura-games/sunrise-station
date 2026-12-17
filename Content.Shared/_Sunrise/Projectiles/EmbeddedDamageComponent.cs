using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Projectiles;

/// <summary>Периодический урон и выпадение застрявшего предмета.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class EmbeddedDamageComponent : Component
{
    [DataField] public TimeSpan Interval = TimeSpan.FromSeconds(2);
    [DataField] public float PainChance = 0.15f;
    [DataField] public float FallChance = 0.05f;
    [DataField(required: true)] public DamageSpecifier PainDamage = new();
    [DataField(required: true)] public DamageSpecifier FallDamage = new();
}
