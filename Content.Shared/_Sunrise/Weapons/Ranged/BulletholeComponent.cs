using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Weapons.Ranged;

[RegisterComponent]
public sealed partial class BulletholeComponent : Component
{
    /// <summary>Число ячеек по каждой стороне стены. Вся сетка должна помещаться в 64 бита.</summary>
    public const int GridSize = 7;

    /// <summary>Число ячеек в маске пробоин.</summary>
    public const int GridCellCount = GridSize * GridSize;

    /// <summary>Координата центра сетки по каждой оси в индексах ячеек.</summary>
    public const float GridCenter = (GridSize - 1) / 2f;

    /// <summary>Ячейки, для которых клиент уже создал слои спрайта.</summary>
    [ViewVariables]
    public ulong RenderedCells;
}

[RegisterComponent]
public sealed partial class BulletholeGeneratorComponent : Component;

[Serializable, NetSerializable]
public enum BulletholeVisuals : byte
{
    /// <summary>Битовая маска занятых ячеек по строкам слева направо, снизу вверх.</summary>
    OccupiedCells,
}
