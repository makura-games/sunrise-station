using Content.Server.Temperature.Components;
using Content.Shared.Atmos;
using Content.Shared.Temperature.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.Temperature.Systems;

/// <summary>
/// Восстанавливает испорченные температуры, чтобы одна сущность не ломала теплообмен остальным.
/// </summary>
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
        ResetTemperatureSlowdown(entity, normal);
    }

    /// <summary>
    /// Заполняет внутреннюю температуру, если она непригодна для расчётов. Обычно это делает MapInit,
    /// но для сущностей, сохранённых на карте уже после него, он повторно не вызывается.
    /// </summary>
    private static void RestoreInternalTemperature(InternalTemperatureComponent inner, TemperatureComponent surface)
    {
        if (inner.HeatCapacity > 0f && float.IsFinite(inner.Temperature))
            return;

        inner.HeatCapacity = surface.HeatCapacity;

        if (!float.IsFinite(inner.Temperature))
            inner.Temperature = surface.Temperature;
    }
}
