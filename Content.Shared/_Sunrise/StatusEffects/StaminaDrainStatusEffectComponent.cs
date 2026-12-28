using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.StatusEffects;

/// <summary>
/// Периодическое истощение выносливости до первого стамина-крита.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class StaminaDrainStatusEffectComponent : Component
{
    /// <summary>Урон выносливости за один импульс.</summary>
    [DataField]
    public float Damage = 10f;

    /// <summary>Интервал между импульсами.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Время следующего импульса.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;

    /// <summary>Инициатор эффекта для журнала урона.</summary>
    public EntityUid? Source;

    /// <summary>Предмет, вызвавший эффект.</summary>
    public EntityUid? Weapon;
}
