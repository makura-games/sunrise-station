using System.Numerics;
using Content.Shared.Construction.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Construction;

/// <summary>
/// Компонент инженерного чертежа, хранящего координаты призраков строительства на сетке станции.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ConstructionBlueprintComponent : Component
{
    /// <summary>
    /// Максимальная дальность установки призраков строительства от игрока.
    /// </summary>
    [DataField]
    public float MaxGhostRange = 20f;

    /// <summary>
    /// Прототип голограммы призрака строительства для предпросмотра.
    /// </summary>
    [DataField]
    public EntProtoId GhostPrototype = "constructionghost";

    /// <summary>
    /// Цвет подсветки призрака при допустимой позиции установки.
    /// </summary>
    [DataField]
    public Color ValidGhostColor = new(48, 255, 48, 128);

    /// <summary>
    /// Цвет подсветки призрака при недопустимой позиции установки.
    /// </summary>
    [DataField]
    public Color InvalidGhostColor = new(255, 48, 48, 128);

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
    [AutoNetworkedField]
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
    public ProtoId<ConstructionPrototype> Prototype;

    /// <summary>
    /// Локальная позиция призрака на сетке станции.
    /// </summary>
    [DataField]
    public Vector2 Position;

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
