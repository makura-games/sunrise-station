using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Lathe;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Shared.Network;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Общая система <see cref="ClockworkWorkshopComponent"/>, обрабатывающая <see cref="LatheCanProduceEvent"/>
/// на клиенте по кешу энергии и на сервере по актуальной энергии культа.
/// </summary>
public abstract partial class SharedClockworkWorkshopSystem : EntitySystem
{
    [Dependency] protected DisguiseSystem Disguise = default!;
    [Dependency] protected EntityQuery<TransformComponent> XformQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheCanProduceEvent>(OnCanProduce);
        SubscribeLocalEvent<ClockworkWorkshopComponent, ActivatableUIOpenAttemptEvent>(OnUiOpenAttempt);
    }

    private void OnUiOpenAttempt(Entity<ClockworkWorkshopComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!args.Cancelled && !CanOperate(ent, args.User, quiet: args.Silent))
            args.Cancel();
    }

    /// <summary>Проверяет доступ к интерфейсу и загрузке материалов верстака.</summary>
    public bool CanOperate(Entity<ClockworkWorkshopComponent> ent, EntityUid user, bool quiet = false)
    {
        var cultist = _cultistQuery.HasComponent(user);
        if (Disguise.IsDisguised(ent.Owner))
        {
            if (cultist && !quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-disguised"), ent.Owner, user);
            return false;
        }

        if (!cultist || (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, user)))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-whitelist-fail"), ent.Owner, user);
            return false;
        }

        if (!XformQuery.TryGetComponent(ent.Owner, out var xform) || !xform.Anchored)
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-not-anchored"), ent.Owner, user);
            return false;
        }

        return true;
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
