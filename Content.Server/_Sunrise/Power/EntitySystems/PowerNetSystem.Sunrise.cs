using Content.Server.Power.Components;
using Content.Shared._Sunrise.AlwaysPoweredMap;
using Content.Shared.Power;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.EntitySystems;

public sealed partial class PowerNetSystem
{
    [Dependency] private EntityQuery<AlwaysPoweredMapComponent> _alwaysPoweredMapQuery = default!;

    /// <summary>
    /// Обновляет приёмники без внутренней батареи. Их тысячи, и почти у всех питание не меняется,
    /// поэтому запитанный приёмник проверяется без единого поиска компонентов.
    /// </summary>
    private void UpdateBatterylessReceivers()
    {
        var enumerator = AllEntityQuery<ApcPowerReceiverComponent>();
        while (enumerator.MoveNext(out var uid, out var receiver))
        {
            var powered = IsPoweredCalculate(receiver)
                || _alwaysPoweredMapQuery.HasComp(Transform(uid).MapUid);

            if (receiver.Powered == powered)
                continue;

            // Приёмники с батареей обрабатывает основной цикл.
            if (_apcBatteryQuery.HasComp(uid))
                continue;

            var metadata = MetaData(uid);
            if (Paused(uid, metadata))
                continue;

            receiver.Powered = powered;
            Dirty(uid, receiver, metadata);

            var ev = new PowerChangedEvent(powered, receiver.NetworkLoad.ReceivingPower);
            RaiseLocalEvent(uid, ref ev);
        }
    }
}
