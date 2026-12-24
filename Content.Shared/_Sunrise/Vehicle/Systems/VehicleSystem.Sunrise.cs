#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Vehicle.Systems;

public sealed partial class VehicleSystem
{
    /// <summary>
    /// Возвращает водителя машины, а для всего остального и для пустой машины - саму сущность.
    /// Нужен там, где клик пришёл от имени меха, а награда или сообщение предназначены пилоту.
    /// </summary>
    public EntityUid GetOperatorOrSelf(EntityUid uid)
    {
        return _vehicleQuery.TryComp(uid, out var vehicle) && vehicle.Operator is { } driver ? driver : uid;
    }
}
