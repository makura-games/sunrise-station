using Content.Shared.Cargo.Prototypes;
using Content.Shared.Radio;
using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Shipyard.Components;

/// <summary>
/// Хранит настройки консоли верфи и связанный с ней шаттл.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShipyardConsoleComponent : Component
{
    /// <summary>
    /// Счёт оплаты покупок и зачисления средств после продажи.
    /// </summary>
    [DataField]
    public ProtoId<CargoAccountPrototype> Account = "Cargo";

    /// <summary>
    /// Прототип стопки валюты верфи; null означает оплату кредитами станции.
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype>? CurrencyStackType;

    /// <summary>
    /// Разрешает выдачу стековой валюты со счёта верфи; банковские кредиты не выдаются.
    /// </summary>
    [DataField]
    public bool AllowCurrencyWithdrawal;

    /// <summary>
    /// Группа прототипов шаттлов в каталоге этой консоли.
    /// </summary>
    [DataField]
    public string VesselGroup = "station";

    /// <summary>
    /// Тег приоритетного дока при выборе места доставки шаттла.
    /// </summary>
    [DataField]
    public string? PriorityTag;

    /// <summary>
    /// Дополнительные прототипы шаттлов сверх каталога выбранной группы.
    /// </summary>
    [DataField]
    public List<ProtoId<ShipyardVesselPrototype>> Vessels = new();

    /// <summary>
    /// Число попыток разыграть разовые скидки на разные суда один раз за раунд.
    /// </summary>
    [DataField]
    public int DiscountCount;

    /// <summary>
    /// Вероятность каждой попытки розыгрыша скидки, от нуля до единицы.
    /// </summary>
    [DataField]
    public float DiscountChance;

    /// <summary>
    /// Доля цены покупки, возвращаемая при продаже шаттла.
    /// </summary>
    [DataField]
    public float SellRate = 0.7f;

    /// <summary>
    /// Максимальное расстояние от края станции для обычной продажи шаттла.
    /// </summary>
    [DataField]
    public float MaxSellDistance = 300f;

    /// <summary>
    /// Задержка между резервированием средств и доставкой купленного шаттла.
    /// </summary>
    [DataField]
    public TimeSpan PurchaseDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Задержка до завершения поставленной в очередь продажи.
    /// </summary>
    [DataField]
    public TimeSpan SaleDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Канал рации для объявлений о покупке и продаже.
    /// </summary>
    [DataField]
    public ProtoId<RadioChannelPrototype> AnnouncementChannel = "Supply";

    /// <summary>
    /// Звук подтверждения успешной операции.
    /// </summary>
    [DataField]
    public SoundSpecifier ConfirmSound = new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg");

    /// <summary>
    /// Звук отказа при недоступности операции.
    /// </summary>
    [DataField]
    public SoundSpecifier ErrorSound = new SoundPathSpecifier("/Audio/Effects/Cargo/buzz_sigh.ogg");

    /// <summary>
    /// Шаттл, связанный с этой консолью.
    /// </summary>
    [AutoNetworkedField]
    public EntityUid? CurrentShuttle;

    /// <summary>
    /// Фактически уплаченная цена связанного шаттла.
    /// </summary>
    [AutoNetworkedField]
    public int CurrentShuttlePrice;

    /// <summary>
    /// Оценочная стоимость шаттла сразу после покупки.
    /// Используется для уменьшения возврата после демонтажа оборудования.
    /// </summary>
    public double InitialShuttleAppraisal;

    /// <summary>
    /// Прототип связанного с консолью шаттла.
    /// </summary>
    [AutoNetworkedField]
    public ProtoId<ShipyardVesselPrototype>? CurrentShuttleVessel;
}
