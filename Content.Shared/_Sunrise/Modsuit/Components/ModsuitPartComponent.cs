using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Humanoid;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared._Sunrise.Modsuit.Components;

/// <summary>
/// Деталь модульного костюма, которая хранится в блоке управления и раскладывается в слот инвентаря.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedModsuitSystem))]
public sealed partial class ModsuitPartComponent : Component
{
    public const string OverslotContainerId = "modsuit_overslot";

    /// <summary>
    /// Надевается ли деталь поверх уже надетой вещи. Вещь хранится внутри и возвращается при складывании.
    /// </summary>
    [DataField]
    public bool CanOverslot;

    /// <summary>
    /// Компоненты, которые есть у детали только в герметичном состоянии.
    /// </summary>
    [DataField, AlwaysPushInheritance]
    public ComponentRegistry SealedComponents = new();

    /// <summary>
    /// Префикс спрайта герметичной детали на владельце. Без него вид детали не меняется.
    /// </summary>
    [DataField]
    public string? SealedPrefix;

    /// <summary>
    /// Дополнительные слои герметичной детали на владельце, например светящийся визор.
    /// </summary>
    [DataField]
    public List<PrototypeLayerData> SealedLayers = new();

    /// <summary>
    /// Слои тела владельца, которые скрывает герметичная деталь, например волосы под закрытым шлемом.
    /// </summary>
    [DataField]
    public HashSet<HumanoidVisualLayers> SealedHiddenLayers = new();

    /// <summary>
    /// Блок управления, которому принадлежит деталь.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Modsuit;

    /// <summary>
    /// Слот инвентаря, в который раскладывается деталь.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Slot = string.Empty;

    /// <summary>
    /// Разложена ли деталь на владельца.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Deployed;

    /// <summary>
    /// Загерметизирована ли деталь.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Sealed;

    /// <summary>
    /// Вещь владельца, поверх которой надета деталь.
    /// </summary>
    [ViewVariables]
    public ContainerSlot OverslotContainer = default!;
}

/// <summary>
/// Данные внешнего вида блока управления и деталей.
/// </summary>
[Serializable, NetSerializable]
public enum ModsuitVisuals : byte
{
    Sealed,
}

/// <summary>
/// Слои спрайта блока управления и деталей.
/// </summary>
[Serializable, NetSerializable]
public enum ModsuitVisualLayers : byte
{
    Base,
}
