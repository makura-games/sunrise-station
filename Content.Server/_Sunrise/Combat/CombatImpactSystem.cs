using Content.Shared._Sunrise.Combat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._Sunrise.Combat;

public sealed partial class CombatImpactSystem : EntitySystem
{
    [Dependency] private SharedCombatContestSystem _contest = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const string WindowTag = "Window";
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseBreakOnHitComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<ThrownItemComponent, ThrowDoHitEvent>(OnHit);
        SubscribeLocalEvent<ThrownItemComponent, StopThrowEvent>(OnStopThrow);
    }

    private void OnMeleeHit(Entity<SunriseBreakOnHitComponent> ent, ref MeleeHitEvent args)
    {
        if (args.IsHit && args.HitEntities.Count > 0)
            TryBreakOnHit(ent.Owner);
    }

    private void OnStopThrow(Entity<ThrownItemComponent> ent, ref StopThrowEvent args)
    {
        TryStopThrow(ent);
    }

    private void OnHit(Entity<ThrownItemComponent> ent, ref ThrowDoHitEvent args)
    {
        TryBreakOnHit(ent.Owner);

        if (ent.Comp == args.Component && ent.Comp.SunriseCombatImpact)
            TryImpact(ent, args.Target);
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

    private bool TryStopThrow(Entity<ThrownItemComponent> ent)
    {
        if (!CanStopThrow(ent))
            return false;

        DoStopThrow(ent);
        return true;
    }

    private bool CanStopThrow(Entity<ThrownItemComponent> ent)
    {
        return !TerminatingOrDeleted(ent.Owner) && ent.Comp.SunriseCombatImpact
               && ent.Comp.SunriseGrabContacts is { Count: 0 } && !_gravity.IsWeightless(ent.Owner);
    }

    private void DoStopThrow(Entity<ThrownItemComponent> ent)
    {
        ent.Comp.SunriseCombatImpact = false;
        Dirty(ent);
        ApplyGrabDamage(ent);
        _stun.TryKnockdown(ent.Owner, TimeSpan.FromSeconds(2), drop: false, force: true);
    }

    private void TryImpact(Entity<ThrownItemComponent> ent, EntityUid obstacle)
    {
        if (!CanImpact(ent, obstacle) || !TryComp<PhysicsComponent>(ent, out var body))
            return;

        // На шаттле учитываем движение самого тела относительно палубы.
        var velocity = ent.Comp.SunriseGrabContacts != null
            ? body.LinearVelocity
            : _physics.GetMapLinearVelocity(ent.Owner, body) - _physics.GetMapLinearVelocity(obstacle);
        var energy = 0.5f * body.Mass * velocity.LengthSquared();
        if (_tags.HasTag(obstacle, WindowTag) || energy > 0 && float.IsFinite(energy))
            DoImpact(ent, obstacle, energy);
    }

    private bool CanImpact(Entity<ThrownItemComponent> ent, EntityUid obstacle)
    {
        if (ent.Comp.Landed || ent.Comp.Thrower == obstacle || obstacle == ent.Owner)
            return false;

        if (HasComp<MobStateComponent>(obstacle))
            return ent.Comp.SunriseGrabContacts is { } contacts && !contacts.Contains(obstacle);

        return TryComp<PhysicsComponent>(obstacle, out var other) && other.BodyType == BodyType.Static;
    }

    private void DoImpact(Entity<ThrownItemComponent> ent, EntityUid obstacle, float energy)
    {
        var hitMob = HasComp<MobStateComponent>(obstacle);
        var hitWindow = ent.Comp.SunriseGrabContacts != null && !hitMob && _tags.HasTag(obstacle, WindowTag);
        var firstGrabImpact = ent.Comp.SunriseGrabContacts is { Count: 0 };
        if (hitMob)
            ent.Comp.SunriseGrabContacts!.Add(obstacle);
        else
        {
            ent.Comp.SunriseCombatImpact = false;
            Dirty(ent);
        }

        var source = ent.Comp.Thrower;
        if (firstGrabImpact)
            ApplyGrabDamage(ent);
        else if (ent.Comp.SunriseGrabContacts == null)
            _stamina.TakeStaminaDamage(ent.Owner, Math.Clamp(MathF.Floor(energy / 200f), 1f, 50f), source: source);

        if (hitMob)
        {
            if (ent.Comp.SunriseGrabContactDamage > 0)
            {
                var contactDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = ent.Comp.SunriseGrabContactDamage } };
                _damage.TryChangeDamage(obstacle, contactDamage, ignoreResistances: true, origin: source,
                    ignoreGlobalModifiers: true, ignoreVariance: true);
            }

            _stun.TryKnockdown(ent.Owner, TimeSpan.FromSeconds(2), drop: false, force: true);
            // Сбитый человек не завершает полёт и не защищает стоящих за ним.
            _stun.TryKnockdown(obstacle, TimeSpan.FromSeconds(2), drop: false);
            return;
        }

        _stun.TryKnockdown(ent.Owner, TimeSpan.FromSeconds(2), drop: false);

        if (hitWindow)
        {
            _damage.TryChangeDamage(ent.Owner, new DamageSpecifier { DamageDict = { ["Slash"] = 15 } }, true, origin: source);
            _popup.PopupEntity(Loc.GetString("sunrise-grab-window-throw-user"), ent.Owner, source, PopupType.LargeCaution);
            _popup.PopupEntity(Loc.GetString("sunrise-grab-window-throw-target"), ent.Owner, ent.Owner, PopupType.LargeCaution);
        }

        if (!TryComp<DamageableComponent>(obstacle, out var structure))
            return;

        var damage = new DamageSpecifier();
        // У стальной стены плоское сопротивление структурному урону равно трём.
        damage.DamageDict.Add("Structural", hitWindow ? 100 : 4 + (int)MathF.Min(energy / 300f, 26f));
        _damage.TryChangeDamage((obstacle, structure), damage, origin: source, ignoreVariance: true);
    }

    private void ApplyGrabDamage(Entity<ThrownItemComponent> ent)
    {
        var (fraction, blunt) = _contest.GetGrabDamage(ent.Comp.Thrower, ent.Owner);
        var applied = _damage.ChangeDamage(ent.Owner, new DamageSpecifier { DamageDict = { ["Blunt"] = blunt } }, origin: ent.Comp.Thrower);
        if (applied.DamageDict.TryGetValue("Blunt", out var received))
            ent.Comp.SunriseGrabContactDamage = received * 0.5f;

        if (!TryComp<StaminaComponent>(ent, out var stamina) || stamina.Critical)
            return;

        _stamina.TakeStaminaDamage(ent.Owner, stamina.CritThreshold * fraction, stamina, source: ent.Comp.Thrower);
    }
}
