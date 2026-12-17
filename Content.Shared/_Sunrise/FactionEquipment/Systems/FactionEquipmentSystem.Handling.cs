using Content.Shared._Sunrise.Hands;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Misc;
using Robust.Shared.Containers;

namespace Content.Shared._Sunrise.FactionEquipment.Systems;

public sealed partial class FactionEquipmentSystem
{
    [Dependency] private ActionBlockerSystem _handlingBlocker = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private EntityQuery<HandsComponent> _handlingHandsQuery = default!;
    [Dependency] private EntityQuery<StorageComponent> _handlingStorageQuery = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _handlingEntityStorageQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _handlingXformQuery = default!;

    private void InitializeHandling()
    {
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, HandInsertionRejectedEvent>(OnHandInsertionRejected);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, PullAttemptEvent>(OnRestrictedPull);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, TetherAttemptEvent>(OnRestrictedTether);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, ContainerGettingInsertedAttemptEvent>(OnRestrictedInsertion);
    }

    private void OnHandInsertionRejected(Entity<RestrictedFactionEquipmentComponent> ent, ref HandInsertionRejectedEvent args)
    {
        if (ent.Comp.RestrictContainers)
            TryRejectUse(ent, args.User);
    }

    private void OnRestrictedPull(Entity<RestrictedFactionEquipmentComponent> ent, ref PullAttemptEvent args)
    {
        if (args.Cancelled || args.PulledUid != ent.Owner)
            return;

        if (!TryPullEquipment(ent.AsNullable(), args.PullerUid))
            args.Cancelled = true;
    }

    private void OnRestrictedTether(Entity<RestrictedFactionEquipmentComponent> ent, ref TetherAttemptEvent args)
    {
        if (!args.Cancelled && !CanTetherEquipment(ent.AsNullable(), args.User))
            args.Cancel();
    }

    private void OnRestrictedInsertion(Entity<RestrictedFactionEquipmentComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (args.Cancelled || CanInsertEquipment(ent.AsNullable(), args.Container, quiet: true))
            return;

        args.Cancel();
        if (ent.Comp.ContainerRejectionPopup is { } message)
            _entityStorage.ReportCloseRejection(args.Container.Owner, message);
    }

    /// <summary>Проверяет перетаскивание; при отказе применяет ограниченный по времени штраф.</summary>
    public bool TryPullEquipment(Entity<RestrictedFactionEquipmentComponent?> ent, EntityUid user)
    {
        if (CanPullEquipment(ent, user, quiet: true))
            return true;

        if (!_net.IsClient && _restrictedQuery.Resolve(ent, ref ent.Comp, false) &&
            !TerminatingOrDeleted(ent) && !Paused(ent) && _timing.CurTime >= ent.Comp.NextPullPenaltyTime)
        {
            ent.Comp.NextPullPenaltyTime = _timing.CurTime + ent.Comp.PullPenaltyCooldown;
            if (ent.Comp.PenaltyDamage != null)
                _damageable.TryChangeDamage(user, ent.Comp.PenaltyDamage, origin: ent.Owner);
            _popup.PopupEntity(Loc.GetString(ent.Comp.PenaltyPopup, ("item", ent.Owner)), ent.Owner, user, PopupType.LargeCaution);
        }
        return false;
    }

    /// <summary>Проверяет допуск к перетаскиванию, не применяя штрафов.</summary>
    public bool CanPullEquipment(Entity<RestrictedFactionEquipmentComponent?> ent, EntityUid user, bool quiet = false)
    {
        return _restrictedQuery.Resolve(ent, ref ent.Comp, false) &&
               (!ent.Comp.RestrictPulling || CanHandleEquipment((ent.Owner, ent.Comp), user, quiet));
    }

    /// <summary>Проверяет допуск к захвату; дистанционный отказ не наносит контактный урон.</summary>
    public bool CanTetherEquipment(Entity<RestrictedFactionEquipmentComponent?> ent, EntityUid? user, bool quiet = false)
    {
        return _restrictedQuery.Resolve(ent, ref ent.Comp, false) &&
               (!ent.Comp.RestrictTethering || user is { } handler && CanHandleEquipment((ent.Owner, ent.Comp), handler, quiet));
    }

    /// <summary>Проверяет контейнер и инициатора переноса, не меняя состояние предмета.</summary>
    public bool CanInsertEquipment(Entity<RestrictedFactionEquipmentComponent?> ent, BaseContainer container, bool quiet = false)
    {
        if (!_restrictedQuery.Resolve(ent, ref ent.Comp, false))
            return false;
        if (!ent.Comp.RestrictContainers || _net.IsClient)
            return true;

        var item = new Entity<RestrictedFactionEquipmentComponent>(ent.Owner, ent.Comp);
        var owner = container.Owner;
        if (ent.Comp.AllowedContainers == null || !_whitelist.IsValid(ent.Comp.AllowedContainers, owner))
            return false;
        if (_handlingHandsQuery.HasComp(owner))
            return CanHandleEquipment(item, owner, quiet);
        if (_handlingEntityStorageQuery.HasComp(owner) && _entityStorage.TryGetClosingUser(owner, out var closer))
            return closer is { } user && CanHandleEquipment(item, user, quiet);

        return HasAllowedActiveAncestor(item, ent.Owner) ||
               _handlingStorageQuery.HasComp(owner) && IsHeldByAllowedActiveUser(item, owner);
    }

    /// <summary>Проверка допуска к перемещению не учитывает маскировку предмета.</summary>
    private bool CanHandleEquipment(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user, bool quiet)
    {
        if (TerminatingOrDeleted(ent) || Paused(ent))
            return false;
        if (_net.IsClient || _whitelist.IsValid(ent.Comp.AllowedUsers, user))
            return true;
        if (!quiet)
            _popup.PopupEntity(Loc.GetString(ent.Comp.PenaltyPopup, ("item", ent.Owner)), ent.Owner, user);
        return false;
    }

    private bool HasAllowedActiveAncestor(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid uid)
    {
        for (var depth = 0; depth < 8; depth++)
        {
            if (!_handlingXformQuery.TryComp(uid, out var xform) || !xform.ParentUid.IsValid())
                return false;
            uid = xform.ParentUid;
            if (CanHandleEquipment(ent, uid, quiet: true))
                return _handlingBlocker.CanInteract(uid, null);
        }
        return false;
    }

    private bool IsHeldByAllowedActiveUser(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid storage)
    {
        return _handlingXformQuery.TryComp(storage, out var xform) &&
               _handlingHandsQuery.TryComp(xform.ParentUid, out var hands) &&
               CanHandleEquipment(ent, xform.ParentUid, quiet: true) &&
               _hands.IsHolding((xform.ParentUid, hands), storage) &&
               _handlingBlocker.CanInteract(xform.ParentUid, null);
    }
}
