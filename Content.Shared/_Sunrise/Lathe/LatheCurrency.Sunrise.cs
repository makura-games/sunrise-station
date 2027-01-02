// ReSharper disable once CheckNamespace
namespace Content.Shared.Lathe;

public sealed partial class LatheComponent
{
    /// <summary>Фактически списанная энергия за текущую единицу продукции.</summary>
    public int CurrentReservedPower;
}

public sealed partial class LatheRecipeBatch
{
    /// <summary>Энергия, зарезервированная за оставшуюся очередь.</summary>
    public int ReservedPower;

    /// <summary>Цена единицы при постановке партии в очередь.</summary>
    public int UnitPowerCost;
}
