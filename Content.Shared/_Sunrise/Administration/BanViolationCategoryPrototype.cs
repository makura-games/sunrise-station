using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Administration;

/// <summary>
/// Категория нарушения, которую указывают при выдаче бана.
/// </summary>
[Prototype]
public sealed partial class BanViolationCategoryPrototype : IPrototype
{
    /// <summary>
    /// Идентификатор хранится в БД и читается внешними сервисами, поэтому не меняется после ввода в работу.
    /// </summary>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Порядок в списке выбора: меньше — выше.
    /// </summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Можно ли выбрать категорию вручную. Служебные категории ставит только сервер.
    /// </summary>
    [DataField]
    public bool Selectable = true;
}
