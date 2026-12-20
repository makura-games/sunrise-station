using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Хранит активные чары предмета, оставшиеся заряды и добавленные компоненты.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class ActiveItemEnchantComponent : Component
{
    /// <summary>
    /// Идентификатор прототипа активных чар.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<ItemEnchantPrototype> EnchantId = default!;

    /// <summary>
    /// Оставшиеся заряды до снятия чар.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int RemainingCharges = 1;

    /// <summary>
    /// Максимальное число зарядов этих чар.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxCharges = 1;

    /// <summary>
    /// Исходный префикс спрайта в руке до зачарования.
    /// </summary>
    [DataField]
    public string? OriginalHeldPrefix;

    /// <summary>
    /// Исходный префикс надетого спрайта до зачарования.
    /// </summary>
    [DataField]
    public string? OriginalEquippedPrefix;

    /// <summary>
    /// Имена добавленных чарами компонентов для удаления при завершении.
    /// </summary>
    [DataField]
    public HashSet<string> AddedComponents = new();
}
