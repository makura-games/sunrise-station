using Robust.Shared.GameStates;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Мех Ратвара: дополнительное сопротивление урону и допуск только праведников.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkMechComponent : Component
{
    /// <summary>Дополнительный набор сопротивлений обращённого меха.</summary>
    [DataField]
    public ProtoId<DamageModifierSetPrototype> DamageModifierSet = "SunriseClockworkMechArmor";

    /// <summary>Доля максимальной прочности, восстанавливаемая повторным базовым импульсом Сердца.</summary>
    [DataField]
    public float RepairFraction = 0.5f;

    /// <summary>Описание принадлежности культу для моделей без заводного облика.</summary>
    [DataField]
    public string ExamineText = "clockwork-mech-examine";
}
