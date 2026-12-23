using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Weapons.Ranged;

[RegisterComponent]
public sealed partial class BulletholeComponent : Component
{
    /// <summary>Число ячеек по каждой стороне стены. Вся сетка должна помещаться в 64 бита.</summary>
    public const int GridSize = 7;

    /// <summary>Число ячеек в сетке пробоин.</summary>
    public const int GridCellCount = GridSize * GridSize;

    /// <summary>Координата центра сетки по каждой оси в индексах ячеек.</summary>
    public const float GridCenter = (GridSize - 1) / 2f;

    /// <summary>У стены срезан верхний левый угол, следы остаются в нижней правой половине тайла.</summary>
    [DataField]
    public bool Diagonal;

    /// <summary>Следы, для которых клиент уже создал слои спрайта.</summary>
    [ViewVariables]
    public BulletholeVisualsData? Rendered;
}

/// <summary>
/// Оставляет следы попаданий на стенах. Вешается на снаряд или хитскан.
/// На самом оружии заменяет вид следа для всех его боеприпасов.
/// </summary>
[RegisterComponent]
public sealed partial class BulletholeGeneratorComponent : Component
{
    /// <summary>
    /// Вид следа. Если null, следы не остаются. Запрет на боеприпасе действует для любого оружия.
    /// </summary>
    [DataField]
    public ProtoId<BulletholeMarkPrototype>? Mark = "SunriseBulletMark";
}

/// <summary>
/// Один след на стене.
/// </summary>
/// <param name="Cell">Индекс ячейки: по строкам слева направо, снизу вверх.</param>
/// <param name="Mark">Вид следа.</param>
[Serializable, NetSerializable]
public readonly record struct BulletholeImpact(byte Cell, ProtoId<BulletholeMarkPrototype> Mark);

/// <summary>
/// Следы попаданий на стене. Экземпляр не меняется после создания, на каждое попадание создаётся новый.
/// </summary>
[Serializable, NetSerializable]
public sealed class BulletholeVisualsData : ICloneable
{
    /// <summary>Следы от самого старого к самому новому.</summary>
    public readonly List<BulletholeImpact> Impacts;

    public BulletholeVisualsData(List<BulletholeImpact> impacts)
    {
        Impacts = impacts;
    }

    public object Clone()
    {
        return this;
    }
}

[Serializable, NetSerializable]
public enum BulletholeVisuals : byte
{
    /// <summary>Следы на стене в виде <see cref="BulletholeVisualsData"/>.</summary>
    Holes,
}
