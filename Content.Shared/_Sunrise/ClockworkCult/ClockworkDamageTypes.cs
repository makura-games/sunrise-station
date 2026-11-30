using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>Проверенные типы групп лечения; порядок распределения старых бюджетов сохранён.</summary>
public static class ClockworkDamageTypes
{
    public static readonly IReadOnlyList<ProtoId<DamageTypePrototype>> Brute = ["Blunt", "Slash", "Piercing"];
    public static readonly IReadOnlyList<ProtoId<DamageTypePrototype>> AuraBurn = ["Heat", "Cold", "Shock", "Caustic"];
    public static readonly IReadOnlyList<ProtoId<DamageTypePrototype>> SlabBurn = ["Heat", "Shock", "Cold", "Caustic"];
}
