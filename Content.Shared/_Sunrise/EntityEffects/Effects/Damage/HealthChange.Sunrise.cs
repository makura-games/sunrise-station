// ReSharper disable once CheckNamespace
namespace Content.Shared.EntityEffects.Effects.Damage;

public sealed partial class HealthChange
{
    /// <summary>Прерывает действия с задержкой при нанесении урона.</summary>
    [DataField]
    public bool InterruptsDoAfters;

    /// <summary>Передаёт инициатора эффекта в DamageableSystem как источник урона.</summary>
    [DataField]
    public bool UseUserAsOrigin;
}
