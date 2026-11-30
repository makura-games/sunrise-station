using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Weapons.Melee.Events;
using Content.Shared.Actions.Events;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Reflect;
using Robust.Server.Audio;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

/// <summary>
/// Управляет фронтальным отражением щита марадёра, порогом урона,
/// уроном выносливости при разоружении и выпадением брони при смерти.
/// </summary>
public sealed partial class ClockworkMarauderSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ClockworkCultistSystem _cultist = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkMarauderComponent> _marauderQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<ReflectiveComponent> _reflectiveQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkMarauderComponent, ProjectileReflectAttemptEvent>(OnProjectileReflectAttempt);
        SubscribeLocalEvent<ClockworkMarauderComponent, HitScanReflectAttemptEvent>(OnHitscanReflectAttempt);
        SubscribeLocalEvent<ClockworkMarauderComponent, SunriseMeleeDamageEvent>(OnMeleeDamage);
        SubscribeLocalEvent<MobStateComponent, DisarmAttemptEvent>(OnDisarmAttempt);
        SubscribeLocalEvent<ClockworkMarauderComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private bool IsFrontalAttack(EntityUid defender, Vector2 incomingDirection)
    {
        if (incomingDirection.LengthSquared() <= 0.0001f)
            return false;

        var facing = _transform.GetWorldRotation(defender).ToWorldVec();
        // Атака считается фронтальной, если её вектор направлен навстречу взгляду мародёра
        return Vector2.Dot(facing, incomingDirection.Normalized()) < 0f;
    }

    private void OnProjectileReflectAttempt(Entity<ClockworkMarauderComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_mobStateQuery.TryGetComponent(ent.Owner, out var mobState) || !_mobState.IsAlive(ent.Owner, mobState))
            return;

        if (!_physicsQuery.TryGetComponent(args.ProjUid, out var physics) ||
            !IsFrontalAttack(ent.Owner, physics.LinearVelocity))
            return;

        var damageTotal = (float) args.Component.Damage.GetTotal();
        var isStaminaOnly = damageTotal <= 0f;

        float chance;
        var isEnergy = false;
        if (isStaminaOnly)
        {
            chance = 1f;
            isEnergy = true;
        }
        else if (_reflectiveQuery.TryGetComponent(args.ProjUid, out var reflective) &&
                 (reflective.Reflective & ReflectType.Energy) != 0)
        {
            chance = ent.Comp.EnergyReflectChance;
            isEnergy = true;
        }
        else
        {
            chance = MathF.Max(ent.Comp.BallisticMinReflectChance, ent.Comp.EnergyReflectChance - damageTotal / ent.Comp.BallisticDamageChanceDivisor);
        }

        if (chance < 1f && !_random.Prob(chance))
            return;

        args.Cancelled = true;

        // Отражаем без автонаведения на стрелка с небольшим случайным разбросом
        var scatter = Angle.FromDegrees(_random.NextFloat(-ent.Comp.ReflectScatter, ent.Comp.ReflectScatter));
        var reflectedVelocity = scatter.RotateVec(-physics.LinearVelocity);
        _physics.SetLinearVelocity(args.ProjUid, reflectedVelocity, body: physics);

        if (reflectedVelocity.LengthSquared() > 0.0001f)
            _transform.SetWorldRotation(args.ProjUid, reflectedVelocity.ToWorldAngle() + args.Component.Angle);

        var sound = isEnergy ? ent.Comp.EnergyReflectSound : ent.Comp.BallisticReflectSound;
        if (sound != null)
            _audio.PlayPvs(sound, ent.Owner);
    }

    private void OnHitscanReflectAttempt(Entity<ClockworkMarauderComponent> ent, ref HitScanReflectAttemptEvent args)
    {
        if (args.Reflected)
            return;

        if (!_mobStateQuery.TryGetComponent(ent.Owner, out var mobState) || !_mobState.IsAlive(ent.Owner, mobState))
            return;

        if (!IsFrontalAttack(ent.Owner, args.Direction))
            return;

        if (!_random.Prob(ent.Comp.EnergyReflectChance))
            return;

        var scatter = Angle.FromDegrees(_random.NextFloat(-ent.Comp.ReflectScatter, ent.Comp.ReflectScatter));
        args.Direction = scatter.RotateVec(-args.Direction);
        args.Reflected = true;
        args.Reflector = ent.Owner;

        if (ent.Comp.EnergyReflectSound != null)
            _audio.PlayPvs(ent.Comp.EnergyReflectSound, ent.Owner);
    }

    private void OnMeleeDamage(Entity<ClockworkMarauderComponent> ent, ref SunriseMeleeDamageEvent args)
    {
        if (args.Cancelled)
            return;

        var positiveTotal = 0f;
        foreach (var val in args.Damage.DamageDict.Values)
        {
            if (val > 0)
                positiveTotal += (float) val;
        }

        // Игнорируем слабые удары ниже порога силы, но пропускаем лечение (отрицательный урон)
        if (positiveTotal > 0f && positiveTotal < ent.Comp.ForceThreshold)
            args.Cancelled = true;
    }

    private void OnDisarmAttempt(Entity<MobStateComponent> target, ref DisarmAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_marauderQuery.TryGetComponent(args.DisarmerUid, out var marauder))
            return;

        if (!_mobStateQuery.TryGetComponent(args.DisarmerUid, out var disarmerState) ||
            !_mobState.IsAlive(args.DisarmerUid, disarmerState))
            return;

        if (!_mobState.IsAlive(target.Owner, target.Comp))
            return;

        // Мародёр не толкает союзных культистов
        if (_cultistQuery.HasComp(target.Owner))
        {
            args.Cancelled = true;
            return;
        }

        _stamina.TakeStaminaDamage(target.Owner, marauder.DisarmStaminaDamage, source: args.DisarmerUid);

        if (marauder.DisarmSound != null)
            _audio.PlayPvs(marauder.DisarmSound, target.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-marauder-disarm-strike", ("target", target.Owner)), target.Owner, args.DisarmerUid);
        args.Cancelled = true;
    }

    private void OnMobStateChanged(Entity<ClockworkMarauderComponent> ent, ref MobStateChangedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (args.NewMobState != MobState.Dead)
            return;

        var coords = _xformQuery.GetComponent(ent.Owner).Coordinates;
        Spawn(ent.Comp.FallenArmorPrototype, coords);
        _cultist.TryDeconvertCultist(ent.Owner, silent: true);
        QueueDel(ent.Owner);
    }
}
