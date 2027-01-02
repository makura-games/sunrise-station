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
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Lock;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Storage.Components;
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
        if (args.Handled || !args.IsHit || args.Direction != null || args.HitEntities.Count != 1)
            return;

        TryFinishGrab(args, args.HitEntities[0]);
    }

    private void TryFinishGrab(MeleeHitEvent hit, EntityUid obstacle)
    {
        if (!CanFinishGrab(hit.User, obstacle, out var target, out var stage))
            return;

        if (obstacle == target.Owner)
        {
            TryFinishWeaponStrike(hit, target);
            return;
        }

        hit.Handled = TryFinishOnObstacle(hit.User, target, stage, obstacle);
        if (hit.Handled)
            hit.SunriseFinisherTarget = target.Owner;
    }

    private bool CanFinishGrab(EntityUid user, EntityUid obstacle, out Entity<PullableComponent> target,
        out SunriseGrabStage stage)
    {
        target = default;
        stage = default;
        if (!TryComp<PullerComponent>(user, out var puller) || puller.Pulling is not { } held
            || !TryComp<SunriseGrabbedComponent>(held, out var grab)
            || !TryComp<PullableComponent>(held, out var pullable) || pullable.Puller != user
            || TerminatingOrDeleted(held) || EntityManager.IsQueuedForDeletion(held)
            || TerminatingOrDeleted(obstacle) || EntityManager.IsQueuedForDeletion(obstacle))
            return false;

        target = (held, pullable);
        stage = grab.Stage;
        return stage == SunriseGrabStage.Hard || stage == SunriseGrabStage.Suffocate && obstacle != held;
    }

    private void TryFinishWeaponStrike(MeleeHitEvent hit, Entity<PullableComponent> target)
    {
        var user = hit.User;
        var weapon = hit.Weapon;
        if (!CanFinishWeaponStrike(user, weapon, out var spear))
            return;

        if (!spear && !_hands.TryDrop(user, weapon, checkActionBlocker: false))
            return;

        if (!_pull.TryStopPull(target, target.Comp, user))
        {
            if (!spear)
                _hands.TryPickupAnyHand(user, weapon, checkActionBlocker: false);
            return;
        }

        hit.SunriseFinisherTarget = target.Owner;
        // Штатный удар обработает сопротивления, событие попадания, звук и запись урона.
        if (!spear)
            hit.BonusDamage += hit.BaseDamage;

        DoFinishWeaponStrike(weapon, user, target, spear);
    }

    private bool CanFinishWeaponStrike(EntityUid user, EntityUid weapon, out bool spear)
    {
        spear = _tags.HasTag(weapon, SpearTag);
        return !TerminatingOrDeleted(weapon) && _hands.IsHolding(user, weapon, out _)
            && (spear || _tags.HasTag(weapon, KnifeTag) && _hands.CanDrop(user, weapon, checkActionBlocker: false));
    }

    private void DoFinishWeaponStrike(EntityUid weapon, EntityUid user, EntityUid target, bool spear)
    {
        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):actor} performed a grab finisher on {ToPrettyString(target):subject} using {ToPrettyString(weapon):tool}");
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

    private bool TryFinishOnObstacle(EntityUid user, Entity<PullableComponent> target,
        SunriseGrabStage stage, EntityUid obstacle)
    {
        if (stage == SunriseGrabStage.Suffocate)
        {
            var table = _tags.HasTag(obstacle, TableTag);
            if (!table && !_tags.HasTag(obstacle, WindowTag))
                return false;

            if (!_pull.TryStopPull(target, target.Comp, user))
                return false;

            if (table)
                DoHitGrabbedTargetOnTable(user, obstacle, target);
            else
                DoHitGrabbedTargetOnWindow(user, obstacle, target);
            return true;
        }

        if (TryComp<DoorComponent>(obstacle, out var door))
            return TryHitGrabbedTargetOnDoor(user, obstacle, door, target);

        if (TryComp<EntityStorageComponent>(obstacle, out var storage))
            return TryHitGrabbedTargetOnStorage(user, obstacle, storage, target);

        if (!HasComp<WallComponent>(obstacle) || _tags.HasTag(obstacle, WindowTag)
            || !_pull.TryStopPull(target, target.Comp, user))
            return false;

        DoHitGrabbedTargetOnWall(user, obstacle, target);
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

    private void DoHitGrabbedTargetOnWall(EntityUid user, EntityUid wall, EntityUid target)
    {
        var direction = Transform(wall).WorldPosition - Transform(target).WorldPosition;
        if (direction.LengthSquared() > 0.001f)
            _throwing.TryThrow(target, Vector2.Normalize(direction) * Math.Clamp(direction.Length(), 0.5f, 2f), 10f,
                user, pushbackRatio: 0f, compensateFriction: false, doSpin: false);

        var (_, bluntDamage) = _contest.GetGrabDamage(user, target);
        _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = bluntDamage } }, origin: user);
        _stamina.TakeStaminaDamage(target, 30f, source: user);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-wall-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-wall-target"), target, target, PopupType.LargeCaution);
    }

    private bool TryHitGrabbedTargetOnDoor(EntityUid user, EntityUid doorUid, DoorComponent door,
        Entity<PullableComponent> target)
    {
        if (door.State != DoorState.Open || !_doors.TryClose(doorUid, door, user)
            || !_pull.TryStopPull(target, target.Comp, user))
            return false;

        _popup.PopupEntity(Loc.GetString("sunrise-grab-door-user"), target.Owner, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-door-target"), target.Owner, target.Owner, PopupType.LargeCaution);
        return true;
    }

    private bool TryHitGrabbedTargetOnStorage(EntityUid user, EntityUid storageUid,
        EntityStorageComponent storage, EntityUid target)
    {
        if (!storage.Open || !_storage.TryCloseStorage(storageUid, user) || storage.Open)
            return false;

        // При закрытии шкаф сам подбирает соседние сущности. Вставка цели прекращает захват.
        if (!storage.Contents.Contains(target)
            && (!_storage.CanInsert(target, storageUid, storage) || !_storage.Insert(target, storageUid, storage)))
        {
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

    private void BreakWindow(EntityUid window, EntityUid source)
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
