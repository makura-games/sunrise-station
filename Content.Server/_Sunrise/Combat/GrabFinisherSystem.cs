using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server._Sunrise.Combat;

public sealed partial class GrabFinisherSystem : EntitySystem
{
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
    [Dependency] private SharedProjectileSystem _projectile = default!;

    private const string KnifeTag = "Knife";
    private const string TableTag = "Table";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
    }

    private void OnMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (args.Handled || !args.IsHit || args.HitEntities.Count == 0)
            return;
        foreach (var target in args.HitEntities)
        {
            if (_tags.HasTag(target, TableTag))
                HitGrabbedTargetOnTable(args.User, target);
            else if (_tags.HasTag(ent.Owner, KnifeTag) && args.HitEntities.Count == 1
                && TryFinishKnifeStrike(ent.Owner, args.User, target))
            {
                args.Handled = true;
                return;
            }
        }
    }

    private bool TryFinishKnifeStrike(EntityUid knife, EntityUid user, EntityUid target)
    {
        if (TerminatingOrDeleted(knife) || TerminatingOrDeleted(target)
            || !TryComp<SunriseGrabbedComponent>(target, out var grab) || grab.Stage != SunriseGrabStage.Hard
            || !TryComp<PullableComponent>(target, out var pulled) || pulled.Puller != user)
            return false;

        if (!_hands.IsHolding(user, knife, out _) || !_hands.TryDrop(user, knife, checkActionBlocker: false)
            || !_pull.TryStopPull(target, pulled, user))
            return false;

        _popup.PopupEntity(Loc.GetString("sunrise-grab-throat-user"), target, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("sunrise-grab-throat-target"), target, target, PopupType.LargeCaution);

        var damage = _melee.GetDamage(knife, user) * 2;
        _damage.TryChangeDamage(target, damage, true, origin: user);
        _statuses.TrySetStatusEffectDuration(target, "StatusEffectMuted", TimeSpan.FromSeconds(15));

        var direction = Transform(target).WorldPosition - Transform(user).WorldPosition;
        if (direction.LengthSquared() < 0.001f)
            direction = Vector2.UnitX;

        var embedded = EnsureComp<EmbeddableProjectileComponent>(knife);
        _transform.SetCoordinates(knife, Transform(target).Coordinates);
        _projectile.EmbedGrabKnife(knife, target, user, embedded);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), force: true, drop: false);
        _throwing.TryThrow(target, direction.Normalized() * 4f, 7f, user, pushbackRatio: 0f, compensateFriction: false, doSpin: false);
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
}
