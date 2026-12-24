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
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wall;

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
    private const string GlassShardTag = "GlassShard";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<GrabFinisherThrownWeaponComponent, StopThrowEvent>(OnFinisherThrowStopped);
    }

    private void OnFinisherThrowStopped(Entity<GrabFinisherThrownWeaponComponent> ent, ref StopThrowEvent args)
    {
        RemCompDeferred<GrabFinisherThrownWeaponComponent>(ent);
    }

    private void OnMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (args.Handled || !args.IsHit || args.HitEntities.Count == 0)
            return;

        if (_tags.HasTag(ent.Owner, GlassShardTag))
            QueueDel(ent.Owner);

        foreach (var target in args.HitEntities)
        {
            if (_tags.HasTag(target, TableTag))
                HitGrabbedTargetOnTable(args.User, target);
            else if (_tags.HasTag(target, WindowTag))
                HitGrabbedTargetOnWindow(args.User, target);
            else if (HasComp<WallComponent>(target))
                HitGrabbedTargetOnWall(args.User, target);
            else if (TryComp<DoorComponent>(target, out var door) && door.State == DoorState.Open)
                HitGrabbedTargetOnDoor(args.User, target, door);
            else if (HasComp<EntityStorageComponent>(target))
                HitGrabbedTargetOnStorage(args.User, target);
            else if (args.HitEntities.Count == 1 && (_tags.HasTag(ent.Owner, KnifeTag) || _tags.HasTag(ent.Owner, SpearTag))
                && TryFinishWeaponStrike(ent.Owner, args.User, target, _tags.HasTag(ent.Owner, SpearTag)))
            {
                args.Handled = true;
                return;
            }
        }
    }

    private bool TryFinishWeaponStrike(EntityUid weapon, EntityUid user, EntityUid target, bool spear)
    {
        if (TerminatingOrDeleted(weapon) || TerminatingOrDeleted(target)
            || !TryComp<SunriseGrabbedComponent>(target, out var grab) || grab.Stage != SunriseGrabStage.Hard
            || !TryComp<PullableComponent>(target, out var pulled) || pulled.Puller != user)
            return false;

        if (!_hands.IsHolding(user, weapon, out _)
            || (!spear && !_hands.TryDrop(user, weapon, checkActionBlocker: false))
            || !_pull.TryStopPull(target, pulled, user))
            return false;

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
            }
        }
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), force: true, drop: false);
        if (!spear)
            _throwing.TryThrow(target, direction.Normalized() * 4f, 7f, user, pushbackRatio: 0f, compensateFriction: false, doSpin: false);
        _popup.PopupEntity(Loc.GetString(spear ? "sunrise-grab-spear-user" : "sunrise-grab-throat-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString(spear ? "sunrise-grab-spear-target" : "sunrise-grab-throat-target"), target, target, PopupType.LargeCaution);
        return true;
    }

    private void HitGrabbedTargetOnTable(EntityUid user, EntityUid table)
    {
        if (!TryComp<PullerComponent>(user, out var puller) || puller.Pulling is not { } target
            || !TryComp<SunriseGrabbedComponent>(target, out var grab) || grab.Stage != SunriseGrabStage.Suffocate
            || !TryComp<PullableComponent>(target, out var pulled) || pulled.Puller != user)
            return;

        var tableCoordinates = Transform(table).Coordinates;
        if (!_pull.TryStopPull(target, pulled, user))
            return;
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

    private void HitGrabbedTargetOnWall(EntityUid user, EntityUid wall)
    {
        if (!TryGetHardGrabTarget(user, out var target, out var pulled))
            return;

        if (!_pull.TryStopPull(target, pulled, user))
            return;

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

    private void HitGrabbedTargetOnDoor(EntityUid user, EntityUid doorUid, DoorComponent door)
    {
        if (!TryGetHardGrabTarget(user, out var target, out var pulled) || !_doors.TryClose(doorUid, door, user))
            return;

        _pull.TryStopPull(target, pulled, user);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-door-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-door-target"), target, target, PopupType.LargeCaution);
    }

    private void HitGrabbedTargetOnStorage(EntityUid user, EntityUid storageUid)
    {
        if (!TryGetHardGrabTarget(user, out var target, out var pulled)
            || !TryComp<EntityStorageComponent>(storageUid, out var storage) || !storage.Open
            || !_storage.TryCloseStorage(storageUid, user))
            return;

        var alreadyInserted = storage.Contents.Contains(target);
        if (!alreadyInserted && !_storage.CanInsert(target, storageUid, storage))
        {
            _storage.OpenStorage((storageUid, storage), user);
            return;
        }

        if (!_pull.TryStopPull(target, pulled, user))
        {
            _storage.OpenStorage((storageUid, storage), user);
            return;
        }

        if (!alreadyInserted && !_storage.Insert(target, storageUid, storage))
        {
            _storage.OpenStorage((storageUid, storage), user);
            return;
        }

        if (TryComp<LockComponent>(storageUid, out var lockComp))
            _locks.TryLock(storageUid, user, lockComp);

        _popup.PopupEntity(Loc.GetString("sunrise-grab-storage-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-storage-target"), target, target, PopupType.LargeCaution);
    }

    private void HitGrabbedTargetOnWindow(EntityUid user, EntityUid window)
    {
        if (!TryGetGrabTarget(user, SunriseGrabStage.Suffocate, out var target, out var pulled) || !_pull.TryStopPull(target, pulled, user))
            return;

        _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Slash"] = 15 } }, true, origin: user);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), force: true, drop: false);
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
}
