using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Shipyard.BUI;

/// <summary>
/// Server-authoritative state displayed by a shipyard console.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleInterfaceState : BoundUserInterfaceState
{
    public readonly ProtoId<CargoAccountPrototype> Account;
    public readonly int Balance;
    public readonly ProtoId<StackPrototype>? CurrencyStackType;
    public readonly bool AllowCurrencyWithdrawal;
    public readonly ProtoId<ShipyardVesselPrototype>? CurrentShuttle;
    public readonly int CurrentShuttleSellValue;
    public readonly float MinimumSellRate;
    public readonly float MaximumSellRate;
    public readonly bool TransactionPending;
    public readonly List<ShipyardVesselData> Vessels;

    public ShipyardConsoleInterfaceState(
        ProtoId<CargoAccountPrototype> account,
        int balance,
        ProtoId<StackPrototype>? currencyStackType,
        bool allowCurrencyWithdrawal,
        ProtoId<ShipyardVesselPrototype>? currentShuttle,
        int currentShuttleSellValue,
        float minimumSellRate,
        float maximumSellRate,
        bool transactionPending,
        List<ShipyardVesselData> vessels)
    {
        Account = account;
        Balance = balance;
        CurrencyStackType = currencyStackType;
        AllowCurrencyWithdrawal = allowCurrencyWithdrawal;
        CurrentShuttle = currentShuttle;
        CurrentShuttleSellValue = currentShuttleSellValue;
        MinimumSellRate = minimumSellRate;
        MaximumSellRate = maximumSellRate;
        TransactionPending = transactionPending;
        Vessels = vessels;
    }
}

/// <summary>
/// Предложение верфи: текущая и обычная цена, скидка, доля возврата и резерв покупки.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct ShipyardVesselData(
    ProtoId<ShipyardVesselPrototype> Id,
    int Price,
    int OriginalPrice,
    int DiscountPercent,
    float SellRate,
    bool DiscountReserved);
