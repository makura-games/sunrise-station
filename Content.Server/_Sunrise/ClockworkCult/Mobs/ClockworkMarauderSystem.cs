using Content.Shared.Trigger.Systems;
using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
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
    [Dependency] private ReflectSystem _reflect = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkMarauderComponent> _marauderQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<ReflectiveComponent> _reflectiveQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkMarauderComponent, ProjectileReflectAttemptEvent>(OnProjectileReflectAttempt);
        SubscribeLocalEvent<ClockworkMarauderComponent, HitScanReflectAttemptEvent>(OnHitscanReflectAttempt);
        SubscribeLocalEvent<MobStateComponent, DisarmAttemptEvent>(OnDisarmAttempt);
        SubscribeLocalEvent<ClockworkMarauderComponent, MobStateChangedEvent>(OnMobStateChanged,
            before: [typeof(TriggerOnMobstateChangeSystem)]);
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

        if (!_physicsQuery.TryGetComponent(args.ProjUid, out var physics))
            return;

        var relativeVelocity = _physics.GetMapLinearVelocity(args.ProjUid, component: physics) - _physics.GetMapLinearVelocity(ent.Owner);
        if (!IsFrontalAttack(ent.Owner, relativeVelocity))
            return;

        var damageTotal = (float) args.Component.Damage.GetTotal();
        var isStaminaOnly = damageTotal <= 0f;

        float chance;
        ReflectType reflectType;
        var isEnergy = false;
        if (isStaminaOnly)
        {
            chance = 1f;
            isEnergy = true;
            reflectType = ReflectType.Energy;
        }
        else if (_reflectiveQuery.TryGetComponent(args.ProjUid, out var reflective) &&
                 (reflective.Reflective & ReflectType.Energy) != 0)
        {
            chance = ent.Comp.EnergyReflectChance;
            isEnergy = true;
            reflectType = reflective.Reflective;
        }
        else
        {
            chance = MathF.Max(ent.Comp.BallisticMinReflectChance, ent.Comp.EnergyReflectChance - damageTotal / ent.Comp.BallisticDamageChanceDivisor);
            reflectType = _reflectiveQuery.TryGetComponent(args.ProjUid, out var ballisticReflective)
                ? ballisticReflective.Reflective
                : ReflectType.NonEnergy;
        }

        if (chance < 1f && !_random.Prob(chance))
            return;

        var sound = isEnergy ? ent.Comp.EnergyReflectSound : ent.Comp.BallisticReflectSound;
        args.Cancelled = _reflect.ApplyProjectileReflection(
            ent.Owner,
            ent.Owner,
            (args.ProjUid, args.Component),
            physics,
            Angle.FromDegrees(ent.Comp.ReflectScatter * 2f),
            reflectType,
            sound: sound,
            showPopup: false);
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

        args.Direction = _reflect.ApplyHitscanReflection(
            ent.Owner,
            ent.Owner,
            args.Shooter,
            args.SourceItem,
            args.Direction,
            Angle.FromDegrees(ent.Comp.ReflectScatter * 2f),
            sound: ent.Comp.EnergyReflectSound,
            showPopup: false);
        args.Reflected = true;
        args.Reflector = ent.Owner;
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

        _cultist.TryDeconvertCultist(ent.Owner, silent: true);
    }
}
