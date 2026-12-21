using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Components;

/// <summary>
/// Описывает один вариант снаряда во взвешенном пуле случайного боеприпаса.
/// </summary>
[DataDefinition]
public sealed partial class RandomAmmoEntry
{
    /// <summary>
    /// Прототип снаряда, который будет создан.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Proto = default!;

    /// <summary>
    /// Относительный вес варианта в пуле.
    /// </summary>
    [DataField]
    public float Weight = 1f;
}

/// <summary>
/// Выбирает снаряд из пула при каждом выстреле оружия.
/// Поддерживает BatteryAmmoProvider, BasicEntityAmmoProvider и MechAmmoProvider.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RandomAmmoComponent : Component
{
    /// <summary>
    /// Взвешенный пул прототипов снарядов.
    /// </summary>
    [DataField(required: true)]
    public List<RandomAmmoEntry> Entries = new();
}
