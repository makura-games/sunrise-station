using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Construction;

/// <summary>
/// Компонент инженерного чертежа, хранящего относительные координаты призраков строительства.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ConstructionBlueprintComponent : Component
{
    /// <summary>
    /// Радиус поиска призраков строительства вокруг игрока при записи чертежа.
    /// </summary>
    [DataField]
    public float ScanRadius = 15f;

    /// <summary>
    /// Максимальное количество призраков строительства, которое можно сохранить в один чертёж.
    /// </summary>
    [DataField]
    public int MaxEntries = 100;

    /// <summary>
    /// Список сохранённых записей о призраках строительства.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<BlueprintGhostEntry> Entries = new();
}

/// <summary>
/// Запись об одном призраке строительства внутри чертежа.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public partial struct BlueprintGhostEntry
{
    /// <summary>
    /// Идентификатор прототипа конструкции.
    /// </summary>
    [DataField]
    public ProtoId<Content.Shared.Construction.Prototypes.ConstructionPrototype> Prototype;

    /// <summary>
    /// Смещение в тайлах относительно точки отсчёта.
    /// </summary>
    [DataField]
    public Vector2i Offset;

    /// <summary>
    /// Направление поворота призрака.
    /// </summary>
    [DataField]
    public Direction Direction;
}

/// <summary>
/// Сетевое событие от клиента на сервер для сохранения отсканированных призраков в чертёж.
/// </summary>
[Serializable, NetSerializable]
public sealed class SaveBlueprintGhostsEvent : EntityEventArgs
{
    public NetEntity Blueprint;
    public List<BlueprintGhostEntry> Entries;

    public SaveBlueprintGhostsEvent(NetEntity blueprint, List<BlueprintGhostEntry> entries)
    {
        Blueprint = blueprint;
        Entries = entries;
    }
}
