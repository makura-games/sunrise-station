using Content.Server.Power.Components;
using Content.Shared._Sunrise.AlwaysPoweredMap;
using Content.Shared.Power;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.EntitySystems;

public sealed partial class PowerNetSystem
{
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly HashSet<EntityUid> _alwaysPoweredMaps = new();

    private void InitializeSunrise()
    {
        SubscribeLocalEvent<AlwaysPoweredMapComponent, ComponentStartup>(OnAlwaysPoweredMapStartup);
        SubscribeLocalEvent<AlwaysPoweredMapComponent, ComponentShutdown>(OnAlwaysPoweredMapShutdown);
    }

    private void OnAlwaysPoweredMapStartup(Entity<AlwaysPoweredMapComponent> ent, ref ComponentStartup args)
    {
        _alwaysPoweredMaps.Add(ent.Owner);
    }

    private void OnAlwaysPoweredMapShutdown(Entity<AlwaysPoweredMapComponent> ent, ref ComponentShutdown args)
    {
        _alwaysPoweredMaps.Remove(ent.Owner);
    }

    private bool IsOnAlwaysPoweredMap(EntityUid uid)
    {
        return _alwaysPoweredMaps.Count > 0
            && _xformQuery.TryComp(uid, out var xform)
            && xform.MapUid is { } mapUid
            && _alwaysPoweredMaps.Contains(mapUid);
    }

    /// <summary>
    /// Обновляет приёмники без внутренней батареи. Их тысячи, и почти у всех питание не меняется,
    /// поэтому запитанный приёмник проверяется без единого поиска компонентов.
    /// </summary>
    private void UpdateBatterylessReceivers()
    {
        var hasAlwaysPoweredMaps = _alwaysPoweredMaps.Count > 0;
        var enumerator = AllEntityQuery<ApcPowerReceiverComponent>();
        while (enumerator.MoveNext(out var uid, out var receiver))
        {
            var powered = IsPoweredCalculate(receiver)
                || (hasAlwaysPoweredMaps && _xformQuery.TryComp(uid, out var xform) && xform.MapUid is { } mapUid && _alwaysPoweredMaps.Contains(mapUid));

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
