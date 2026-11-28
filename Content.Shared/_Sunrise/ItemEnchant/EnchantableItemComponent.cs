using Content.Shared._Sunrise.FactionWorkshop;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class EnchantableItemComponent : Component
{
    /// <summary>
    /// Необязательная фракция, чья энергия расходуется на чары. Без фракции чары бесплатны.
    /// </summary>
    [DataField]
    public ProtoId<SunriseFactionPrototype>? Faction;
    /// <summary>
    /// Текущие чары предмета.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ItemEnchantPrototype>? AppliedEnchant;

    /// <summary>
    /// Разрешённые чары; при отсутствии списка допустим любой прототип.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<ItemEnchantPrototype>>? AllowedEnchants;

    /// <summary>
    /// Устаревшее поле; добавленные компоненты учитываются в ActiveItemEnchantComponent.
    /// </summary>
    [DataField]
    public HashSet<string> AddedComponents = new();
}
