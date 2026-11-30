using Robust.Shared.GameStates;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Мех Ратвара: дополнительное сопротивление урону и допуск только праведников.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkMechComponent : Component
{
    /// <summary>Прибавка к сопротивлению каждого типа урона: 0,1 соответствует десяти пунктам брони SS13.</summary>
    [DataField]
    public float ResistanceBonus = 0.1f;

    /// <summary>Доля максимальной прочности, восстанавливаемая повторным базовым импульсом Сердца.</summary>
    [DataField]
    public float RepairFraction = 0.5f;

    /// <summary>Тип повреждений для синхронизации прочности, если она была изменена напрямую без Damageable.</summary>
    [DataField]
    public ProtoId<DamageTypePrototype> IntegrityDamageType = "Blunt";

    /// <summary>Описание принадлежности культу для моделей без заводного облика.</summary>
    [DataField]
    public string ExamineText = "clockwork-mech-examine";
}
