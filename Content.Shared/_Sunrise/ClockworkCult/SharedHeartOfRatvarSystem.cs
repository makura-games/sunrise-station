using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Systems;
using Content.Shared.Disposal.Components;
using Content.Shared.DragDrop;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Общая (Shared) логика drag-and-drop для установки циферблата в Сердце Ратвара
/// и защита небесных деталей от перетаскивания, помещения в сторонние контейнеры, сумки и мусоропроводы не-культистами.
/// </summary>
public sealed partial class SharedHeartOfRatvarSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkPartComponent> _partQuery = default!;
    [Dependency] private EntityQuery<DisposalUnitComponent> _disposalQuery = default!;
    [Dependency] private EntityQuery<StorageComponent> _storageQuery = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _entityStorageQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private EntityUid? _authorizedEntityStorageClose;
    private GameTick _authorizedEntityStorageCloseTick;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkPartComponent, CanDragEvent>(OnPartCanDrag);
        SubscribeLocalEvent<ClockworkPartComponent, PullAttemptEvent>(OnPartPullAttempt);
        SubscribeLocalEvent<ClockworkPartComponent, ContainerGettingInsertedAttemptEvent>(OnPartGettingInsertedAttempt);
        SubscribeLocalEvent<HeartOfRatvarComponent, CanDropTargetEvent>(OnHeartCanDropTarget);
        SubscribeLocalEvent<EntityStorageComponent, StorageBeforeCloseEvent>(OnEntityStorageBeforeClose);
        SubscribeLocalEvent<EntityStorageComponent, StorageAfterCloseEvent>(OnEntityStorageAfterClose);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _authorizedEntityStorageClose = null;
        _authorizedEntityStorageCloseTick = default;
    }

    private void OnPartCanDrag(Entity<ClockworkPartComponent> ent, ref CanDragEvent args)
    {
        if (ent.Comp.PartType == ClockworkPartType.Dial)
            args.Handled = true;
    }

    private void OnPartPullAttempt(Entity<ClockworkPartComponent> ent, ref PullAttemptEvent args)
    {
        if (args.PulledUid != ent.Owner || _cultistQuery.HasComponent(args.PullerUid))
            return;

        args.Cancelled = true;

        if (!_timing.IsFirstTimePredicted)
            return;

        var curTime = _timing.CurTime;
        if (curTime < ent.Comp.NextPullBurnTime)
            return;

        ent.Comp.NextPullBurnTime = curTime + ent.Comp.PullBurnCooldown;
        Dirty(ent.Owner, ent.Comp);
        _damageable.TryChangeDamage(args.PullerUid, ent.Comp.NonCultistBurnDamage, origin: ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-part-non-cultist-burn"), ent.Owner, args.PullerUid, PopupType.LargeCaution);
    }

    private void OnHeartCanDropTarget(Entity<HeartOfRatvarComponent> ent, ref CanDropTargetEvent args)
    {
        if (args.Handled)
            return;

        if (!_cultistQuery.HasComponent(args.User))
            return;

        if (!_partQuery.TryGetComponent(args.Dragged, out var part))
            return;

        if (part.PartType != ClockworkPartType.Dial || !ent.Comp.CurseDial)
            return;

        args.CanDrop = true;
        args.Handled = true;
    }

    private void OnPartGettingInsertedAttempt(Entity<ClockworkPartComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var containerOwner = args.Container.Owner;

        // Запрещаем утилизацию небесных деталей через мусоропроводы (DisposalUnit).
        if (_disposalQuery.HasComponent(containerOwner))
        {
            args.Cancel();
            return;
        }

        // В руки деталь может брать только культист.
        if (_handsQuery.HasComponent(containerOwner))
        {
            if (!_cultistQuery.HasComponent(containerOwner))
                args.Cancel();
            return;
        }

        // В сумки/рюкзаки (StorageComponent) разрешаем вставку только если активный культист держит деталь
        // (например, кладёт её в рюкзак на полу) или держит саму сумку в руке.
        if (_storageQuery.HasComponent(containerOwner))
        {
            if (!HasActiveCultistAncestor(ent.Owner) && !IsHeldByActiveCultist(containerOwner))
                args.Cancel();
            return;
        }

        // В ящики/шкафчики (EntityStorageComponent) разрешаем вставку только при закрытии культистом или от культиста-предка.
        if (_entityStorageQuery.HasComponent(containerOwner))
        {
            var isAuthorizedClose = _authorizedEntityStorageClose == containerOwner &&
                                    _authorizedEntityStorageCloseTick == _timing.CurTick;
            if (!isAuthorizedClose && !HasActiveCultistAncestor(ent.Owner))
                args.Cancel();
            return;
        }

        // Все прочие контейнеры (грабберы мехов/боргов, бины, слоты предметов и т.д.) запрещены.
        args.Cancel();
    }

    private bool HasActiveCultistAncestor(EntityUid uid)
    {
        var current = uid;
        for (var i = 0; i < 8; i++)
        {
            if (!_xformQuery.TryGetComponent(current, out var xform))
                return false;

            var parent = xform.ParentUid;
            if (!parent.IsValid())
                return false;

            if (_cultistQuery.HasComponent(parent))
                return _actionBlocker.CanInteract(parent, null);

            current = parent;
        }

        return false;
    }

    private bool IsHeldByActiveCultist(EntityUid storageUid)
    {
        if (!_xformQuery.TryGetComponent(storageUid, out var xform))
            return false;

        var parent = xform.ParentUid;
        if (!parent.IsValid() ||
            !_cultistQuery.HasComponent(parent) ||
            !_handsQuery.TryGetComponent(parent, out var hands))
        {
            return false;
        }

        return _hands.IsHolding((parent, hands), storageUid) && _actionBlocker.CanInteract(parent, null);
    }

    private void OnEntityStorageBeforeClose(Entity<EntityStorageComponent> ent, ref StorageBeforeCloseEvent args)
    {
        if (args.User != null && _cultistQuery.HasComponent(args.User.Value))
        {
            _authorizedEntityStorageClose = ent.Owner;
            _authorizedEntityStorageCloseTick = _timing.CurTick;
            return;
        }

        var blocked = new List<EntityUid>();
        foreach (var item in args.Contents)
        {
            if (_partQuery.HasComponent(item))
                blocked.Add(item);
        }

        if (blocked.Count == 0)
            return;

        foreach (var item in blocked)
        {
            args.Contents.Remove(item);
        }

        if (args.User != null)
        {
            _popup.PopupEntity(
                Loc.GetString("clockwork-part-non-cultist-container-blocked"),
                ent.Owner,
                args.User.Value,
                PopupType.MediumCaution);
        }
    }

    private void OnEntityStorageAfterClose(Entity<EntityStorageComponent> ent, ref StorageAfterCloseEvent args)
    {
        if (_authorizedEntityStorageClose == ent.Owner)
        {
            _authorizedEntityStorageClose = null;
            _authorizedEntityStorageCloseTick = default;
        }
    }
}
