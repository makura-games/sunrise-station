using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Clothing;

/// <summary>
///     Хранит порядок, в котором к форме прикреплялись медали. Добавляется автоматически при первом прикреплении.
/// </summary>
/// <remarks>
///     Порядок ведёт сервер и передаёт клиентам, поэтому медаль на спрайте формы одинакова у всех наблюдателей,
///     в том числе у тех, кто подключился позже.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(ClothingMedalsSystem))]
public sealed partial class ClothingMedalsComponent : Component
{
    /// <summary>
    ///     Прикреплённые медали от самой ранней к последней.
    /// </summary>
    [AutoNetworkedField]
    public List<EntityUid> Order = new();
}

/// <summary>
///     Событие завершения do-after при снятии медали с чужой надетой формы.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class DetachMedalDoAfterEvent : SimpleDoAfterEvent
{
    public string SlotId;

    public DetachMedalDoAfterEvent(string slotId)
    {
        SlotId = slotId;
    }
}
