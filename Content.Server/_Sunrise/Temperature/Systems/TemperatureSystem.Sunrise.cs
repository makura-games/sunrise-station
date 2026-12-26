using Content.Shared.Atmos;
using Content.Shared.Temperature.Components;

namespace Content.Server.Temperature.Systems;

public sealed partial class TemperatureSystem
{
    /// <summary>
    /// Возвращает сущности обычную температуру, если текущая испорчена, и пишет в лог, у кого это случилось.
    /// </summary>
    private void ResetInvalidTemperature(Entity<TemperatureComponent> entity)
    {
        if (float.IsFinite(entity.Comp.Temperature))
            return;

        Log.Error($"Invalid temperature {entity.Comp.Temperature} on {ToPrettyString(entity)}, heat capacity {entity.Comp.HeatCapacity}, resetting");

        var normal = _thermalRegulatorQuery.CompOrNull(entity)?.NormalBodyTemperature ?? Atmospherics.T20C;
        SetTemperature(entity.AsNullable(), normal);
    }
}
