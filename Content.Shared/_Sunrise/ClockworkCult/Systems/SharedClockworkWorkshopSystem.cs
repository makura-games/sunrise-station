using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Lathe;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Общая система <see cref="ClockworkWorkshopComponent"/>, обрабатывающая <see cref="LatheCanProduceEvent"/>
/// на клиенте по кешу энергии и на сервере по актуальной энергии культа.
/// </summary>
public abstract partial class SharedClockworkWorkshopSystem : EntitySystem
{
    [Dependency] protected DisguiseSystem Disguise = default!;
    [Dependency] protected EntityQuery<TransformComponent> XformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheCanProduceEvent>(OnCanProduce);
    }

    protected bool IsWorkshopOperational(EntityUid uid)
    {
        return XformQuery.TryGetComponent(uid, out var xform)
            && xform.Anchored
            && !Disguise.IsDisguised(uid);
    }

    protected virtual int GetAvailablePower(Entity<ClockworkWorkshopComponent> ent)
    {
        return ent.Comp.CachedAvailablePower;
    }

    private void OnCanProduce(Entity<ClockworkWorkshopComponent> ent, ref LatheCanProduceEvent args)
    {
        if (args.Cancelled)
            return;

        if (!IsWorkshopOperational(ent.Owner))
        {
            args.Cancelled = true;
            return;
        }

        if (args.Recipe.PowerCost > 0)
        {
            var requiredPower = args.Recipe.PowerCost * args.Quantity;
            if (GetAvailablePower(ent) < requiredPower)
                args.Cancelled = true;
        }
    }
}
