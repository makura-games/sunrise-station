using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Doors.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Sunrise.Combat;
using Content.Shared.Administration.Logs;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wall;
using Robust.Shared.Audio;

namespace Content.Server._Sunrise.Combat;

public sealed partial class GrabFinisherSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private StatusEffectsSystem _statuses = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PullingSystem _pull = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedCombatContestSystem _contest = default!;
    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private EntityStorageSystem _storage = default!;
    [Dependency] private LockSystem _locks = default!;

    private const string KnifeTag = "Knife";
    private const string TableTag = "Table";
    private const string WindowTag = "Window";
    private const string SpearTag = "Spear";
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<GrabFinisherThrownWeaponComponent, StopThrowEvent>(OnFinisherThrowStopped);
        SubscribeLocalEvent<GrabFinisherThrownWeaponComponent, EmbedDetachEvent>(OnFinisherDetached);
        SubscribeLocalEvent<FinisherThrowEndedEvent>(OnFinisherThrowEnded);
    }

    private void OnFinisherThrowStopped(Entity<GrabFinisherThrownWeaponComponent> ent, ref StopThrowEvent args)
    {
        // Бросок может остановиться внутри обработки попадания до того, как нож воткнётся.
        QueueLocalEvent(new FinisherThrowEndedEvent(ent));
    }

    private void OnFinisherThrowEnded(FinisherThrowEndedEvent args)
    {
        if (!args.Weapon.Comp.Deleted)
            RestoreEmbedding(args.Weapon);
    }

    private void OnFinisherDetached(Entity<GrabFinisherThrownWeaponComponent> ent, ref EmbedDetachEvent args)
    {
        RestoreEmbedding(ent);
    }

    private void RestoreEmbedding(Entity<GrabFinisherThrownWeaponComponent> ent)
    {
        if (TryComp<EmbeddableProjectileComponent>(ent, out var projectile))
        {
            if (projectile.EmbeddedIntoUid != null)
                return;

            if (ent.Comp.OriginalEmbedding is { } original)
            {
                projectile.Sound = original.Sound;
                projectile.Offset = original.Offset;
                Dirty(ent.Owner, projectile);
            }
            else
                RemCompDeferred<EmbeddableProjectileComponent>(ent);
        }

        RemComp<GrabFinisherThrownWeaponComponent>(ent);
    }

    private void OnMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (args.Handled || !args.IsHit || args.HitEntities.Count == 0)
            return;

        TryBreakOnHit(ent.Owner);

        foreach (var target in args.HitEntities)
        {
            if (_tags.HasTag(target, TableTag))
                TryHitGrabbedTargetOnTable(args.User, target);
            else if (_tags.HasTag(target, WindowTag))
                TryHitGrabbedTargetOnWindow(args.User, target);
            else if (HasComp<WallComponent>(target))
                TryHitGrabbedTargetOnWall(args.User, target);
            else if (TryComp<DoorComponent>(target, out var door) && door.State == DoorState.Open)
                TryHitGrabbedTargetOnDoor(args.User, target, door);
            else if (HasComp<EntityStorageComponent>(target))
                TryHitGrabbedTargetOnStorage(args.User, target);
            else if (args.HitEntities.Count == 1 && (_tags.HasTag(ent.Owner, KnifeTag) || _tags.HasTag(ent.Owner, SpearTag))
                && TryFinishWeaponStrike(ent.Owner, args.User, target, _tags.HasTag(ent.Owner, SpearTag)))
            {
                args.Handled = true;
                return;
            }
        }
    }

    private bool TryBreakOnHit(EntityUid item)
    {
        if (!CanBreakOnHit(item))
            return false;

        DoBreakOnHit(item);
        return true;
    }

    private bool CanBreakOnHit(EntityUid item)
    {
        return HasComp<SunriseBreakOnHitComponent>(item);
    }

    private void DoBreakOnHit(EntityUid item)
    {
        QueueDel(item);
    }

    private bool TryFinishWeaponStrike(EntityUid weapon, EntityUid user, EntityUid target, bool spear)
    {
        if (!CanFinishWeaponStrike(weapon, user, target, spear, out var pulled))
            return false;

        if (!_pull.TryStopPull(target, pulled, user))
            return false;

        if (!spear && !_hands.TryDrop(user, weapon, checkActionBlocker: false))
            return false;

        DoFinishWeaponStrike(weapon, user, target, spear);
        return true;
    }

    private bool CanFinishWeaponStrike(EntityUid weapon, EntityUid user, EntityUid target, bool spear, out PullableComponent pulled)
    {
        pulled = default!;
        if (TerminatingOrDeleted(weapon) || TerminatingOrDeleted(target)
            || !TryComp<SunriseGrabbedComponent>(target, out var grab) || grab.Stage != SunriseGrabStage.Hard
            || !TryComp<PullableComponent>(target, out var targetPullable) || targetPullable.Puller != user
            || !_hands.IsHolding(user, weapon, out _))
            return false;

        if (!spear && !_hands.CanDrop(user, weapon, checkActionBlocker: false))
            return false;

        pulled = targetPullable;
        return true;
    }

    private void DoFinishWeaponStrike(EntityUid weapon, EntityUid user, EntityUid target, bool spear)
    {
        var damage = _melee.GetDamage(weapon, user) * (spear ? 1 : 2);
        _damage.TryChangeDamage(target, damage, out var damageResult, origin: user);
        _adminLogger.Add(LogType.MeleeHit,
            LogImpact.Medium,
            $"{ToPrettyString(user):actor} melee attacked (grab finisher) {ToPrettyString(target):subject} using {ToPrettyString(weapon):tool} and dealt {damageResult.GetTotal():damage} damage");
        if (!spear)
            _statuses.TryUpdateStatusEffectDuration(target, "StatusEffectMuted", TimeSpan.FromSeconds(15));

        var direction = Transform(target).WorldPosition - Transform(user).WorldPosition;
        if (direction.LengthSquared() < 0.001f)
            direction = Vector2.UnitX;

        if (!spear)
        {
            var weaponDirection = Transform(target).WorldPosition - Transform(weapon).WorldPosition;
            if (weaponDirection.LengthSquared() < 0.001f)
                weaponDirection = direction;

            if (_throwing.TryThrow(weapon, weaponDirection, 10f, user, pushbackRatio: 0f, compensateFriction: false))
            {
                var finisherThrow = EnsureComp<GrabFinisherThrownWeaponComponent>(weapon);
                finisherThrow.Target = target;
                if (EnsureComp<EmbeddableProjectileComponent>(weapon, out var embeddable))
                    finisherThrow.OriginalEmbedding = (embeddable.Sound, embeddable.Offset);

                embeddable.Sound = new SoundPathSpecifier("/Audio/Weapons/star_hit.ogg");
                embeddable.Offset = new Vector2(-0.15f, 0f);
                Dirty(weapon, embeddable);
            }
        }
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), force: true, drop: false);
        if (!spear)
            _throwing.TryThrow(target, direction.Normalized() * 4f, 7f, user, pushbackRatio: 0f, compensateFriction: false, doSpin: false);
        _popup.PopupEntity(Loc.GetString(spear ? "sunrise-grab-spear-user" : "sunrise-grab-throat-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString(spear ? "sunrise-grab-spear-target" : "sunrise-grab-throat-target"), target, target, PopupType.LargeCaution);
    }

    private bool TryHitGrabbedTargetOnTable(EntityUid user, EntityUid table)
    {
        if (!CanHitGrabbedTargetOnTable(user, out var target, out var pulled))
            return false;

        if (!_pull.TryStopPull(target, pulled, user))
            return false;

        DoHitGrabbedTargetOnTable(user, table, target);
        return true;
    }

    private bool CanHitGrabbedTargetOnTable(EntityUid user, out EntityUid target, out PullableComponent pulled)
    {
        target = default;
        pulled = default!;
        if (!TryComp<PullerComponent>(user, out var puller) || puller.Pulling is not { } held
            || !TryComp<SunriseGrabbedComponent>(held, out var grab) || grab.Stage != SunriseGrabStage.Suffocate
            || !TryComp<PullableComponent>(held, out var targetPullable) || targetPullable.Puller != user)
            return false;

        target = held;
        pulled = targetPullable;
        return true;
    }

    private void DoHitGrabbedTargetOnTable(EntityUid user, EntityUid table, EntityUid target)
    {
        var tableCoordinates = Transform(table).Coordinates;
        var direction = Transform(table).WorldPosition - Transform(target).WorldPosition;
        if (direction.LengthSquared() > 0.001f)
            _throwing.TryThrow(target, Vector2.Normalize(direction) * 0.75f, 8f, user, pushbackRatio: 0f, compensateFriction: false, doSpin: false);
        else
            _transform.SetCoordinates(target, tableCoordinates);

        _stamina.TakeStaminaDamage(target, 10f, source: user);
        _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, true, origin: user);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), force: true, drop: false);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-table-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-table-target"), target, target, PopupType.LargeCaution);
        var tableDamage = new DamageSpecifier { DamageDict = { ["Structural"] = 20 } };
        if (TryComp<DamageableComponent>(table, out var structure))
            _damage.TryChangeDamage((table, structure), tableDamage, true, origin: user, ignoreVariance: true);
    }

    private bool TryHitGrabbedTargetOnWall(EntityUid user, EntityUid wall)
    {
        if (!CanHitGrabbedTargetOnWall(user, out var target, out var pulled))
            return false;

        if (!_pull.TryStopPull(target, pulled, user))
            return false;

        DoHitGrabbedTargetOnWall(user, wall, target);
        return true;
    }

    private bool CanHitGrabbedTargetOnWall(EntityUid user, out EntityUid target, out PullableComponent pulled)
    {
        return TryGetHardGrabTarget(user, out target, out pulled);
    }

    private void DoHitGrabbedTargetOnWall(EntityUid user, EntityUid wall, EntityUid target)
    {
        var direction = Transform(wall).WorldPosition - Transform(target).WorldPosition;
        if (direction.LengthSquared() > 0.001f)
            _throwing.TryThrow(target, Vector2.Normalize(direction) * Math.Clamp(direction.Length(), 0.5f, 2f), 10f,
                user, pushbackRatio: 0f, compensateFriction: false, doSpin: false);

        var massRatio = _contest.MassRatio(user, target);
        var bluntDamage = massRatio switch
        {
            > 1.25f => 15,
            < 0.80f => 5,
            _ => 10,
        };
        _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = bluntDamage } }, origin: user);
        _stamina.TakeStaminaDamage(target, 30f, source: user);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-wall-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-wall-target"), target, target, PopupType.LargeCaution);
    }

    private bool TryHitGrabbedTargetOnDoor(EntityUid user, EntityUid doorUid, DoorComponent door)
    {
        if (!CanHitGrabbedTargetOnDoor(user, doorUid, door, out var target, out var pulled))
            return false;

        if (!_pull.TryStopPull(target, pulled, user))
            return false;

        return DoHitGrabbedTargetOnDoor(user, doorUid, door, target);
    }

    private bool CanHitGrabbedTargetOnDoor(EntityUid user, EntityUid doorUid, DoorComponent door,
        out EntityUid target, out PullableComponent pulled)
    {
        return TryGetHardGrabTarget(user, out target, out pulled) && _doors.CanClose(doorUid, door, user);
    }

    private bool DoHitGrabbedTargetOnDoor(EntityUid user, EntityUid doorUid, DoorComponent door, EntityUid target)
    {
        if (!_doors.TryClose(doorUid, door, user))
            return false;

        _popup.PopupEntity(Loc.GetString("sunrise-grab-door-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-door-target"), target, target, PopupType.LargeCaution);
        return true;
    }

    private bool TryHitGrabbedTargetOnStorage(EntityUid user, EntityUid storageUid)
    {
        if (!CanHitGrabbedTargetOnStorage(user, storageUid, out var target, out var pulled, out var storage))
            return false;

        return DoHitGrabbedTargetOnStorage(user, storageUid, target, pulled, storage);
    }

    private bool CanHitGrabbedTargetOnStorage(EntityUid user, EntityUid storageUid, out EntityUid target,
        out PullableComponent pulled, out EntityStorageComponent storage)
    {
        target = default;
        pulled = default!;
        storage = default!;
        if (!TryGetHardGrabTarget(user, out var grabbed, out var targetPullable)
            || !TryComp<EntityStorageComponent>(storageUid, out var storageComponent) || !storageComponent.Open
            || !_storage.CanClose(storageUid, user))
            return false;

        target = grabbed;
        pulled = targetPullable;
        storage = storageComponent;
        return true;
    }

    private bool DoHitGrabbedTargetOnStorage(EntityUid user, EntityUid storageUid, EntityUid target,
        PullableComponent pulled, EntityStorageComponent storage)
    {
        if (!_storage.TryCloseStorage(storageUid, user))
            return false;

        var alreadyInserted = storage.Contents.Contains(target);
        if (!alreadyInserted && !_storage.CanInsert(target, storageUid, storage))
        {
            _storage.OpenStorage((storageUid, storage), user);
            return false;
        }

        if (!_pull.TryStopPull(target, pulled, user))
        {
            _storage.OpenStorage((storageUid, storage), user);
            return false;
        }

        if (!alreadyInserted && !_storage.Insert(target, storageUid, storage))
        {
            _pull.TryStartPull(user, target);
            _storage.OpenStorage((storageUid, storage), user);
            return false;
        }

        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):actor} forced {ToPrettyString(target):subject} into {ToPrettyString(storageUid):storage} (grab finisher)");
        if (TryComp<LockComponent>(storageUid, out var lockComp))
            _locks.TryLock(storageUid, user, lockComp);

        _popup.PopupEntity(Loc.GetString("sunrise-grab-storage-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-storage-target"), target, target, PopupType.LargeCaution);
        return true;
    }

    private bool TryHitGrabbedTargetOnWindow(EntityUid user, EntityUid window)
    {
        if (!CanHitGrabbedTargetOnWindow(user, out var target, out var pulled))
            return false;

        if (!_pull.TryStopPull(target, pulled, user))
            return false;

        DoHitGrabbedTargetOnWindow(user, window, target);
        return true;
    }

    private bool CanHitGrabbedTargetOnWindow(EntityUid user, out EntityUid target, out PullableComponent pulled)
    {
        return TryGetGrabTarget(user, SunriseGrabStage.Suffocate, out target, out pulled);
    }

    private void DoHitGrabbedTargetOnWindow(EntityUid user, EntityUid window, EntityUid target)
    {
        _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Slash"] = 15 } }, true, origin: user);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), force: true, drop: false);
        _adminLogger.Add(LogType.MeleeHit, LogImpact.Medium,
            $"{ToPrettyString(user):actor} slammed {ToPrettyString(target):subject} into {ToPrettyString(window):window} (grab finisher)");
        BreakWindow(window, user);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-window-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-window-target"), target, target, PopupType.LargeCaution);
    }

    private bool TryGetHardGrabTarget(EntityUid user, out EntityUid target, out PullableComponent pulled)
    {
        return TryGetGrabTarget(user, SunriseGrabStage.Hard, out target, out pulled);
    }

    private bool TryGetGrabTarget(EntityUid user, SunriseGrabStage stage, out EntityUid target, out PullableComponent pulled)
    {
        target = default;
        pulled = default!;
        if (!TryComp<PullerComponent>(user, out var puller) || puller.Pulling is not { } held
            || !TryComp<SunriseGrabbedComponent>(held, out var grab) || grab.Stage != stage
            || !TryComp<PullableComponent>(held, out var heldPullable) || heldPullable.Puller != user)
            return false;

        target = held;
        pulled = heldPullable;
        return true;
    }

    public void BreakWindow(EntityUid window, EntityUid source)
    {
        if (!TryComp<DamageableComponent>(window, out var structure))
            return;

        _damage.TryChangeDamage((window, structure), new DamageSpecifier { DamageDict = { ["Structural"] = 100 } }, true, origin: source, ignoreVariance: true);
    }

    private sealed class FinisherThrowEndedEvent(Entity<GrabFinisherThrownWeaponComponent> weapon) : EntityEventArgs
    {
        public readonly Entity<GrabFinisherThrownWeaponComponent> Weapon = weapon;
    }
}
