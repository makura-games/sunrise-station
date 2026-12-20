using Content.Shared._Starlight.Weapons.Cover.Components;
using Content.Shared._Starlight.Weapons.Cover.Systems;
using Content.Shared._Starlight.Random;
using Content.Shared._Starlight.Traits.Unlucky;
using Content.Shared._Sunrise.Movement.Pulling;
using Content.Shared._Sunrise.Structures.Flip;
using Content.Shared.Climbing.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Physics;
using Content.Shared.Stunnable;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Storage.Components;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Collision.Shapes;
using System.Numerics;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._Starlight.Structures.Flip;

public sealed partial class SharedStructureFlipSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedProjectileCoverSystem _cover = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPullingAnimationSystem _pullAnimation = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CrushedAppearanceSystem _crushedAppearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private const float TablePullMoveDistance = 0.15f;

    private static readonly SoundSpecifier _flipSound =
        new SoundCollectionSpecifier("MetalThud") { Params = AudioParams.Default.WithVariation(0.125f) };

    [SubscribeLocalEvent]
    private void OnTablePullAttempt(Entity<FlippableStructureComponent> ent, ref TablePullAttemptEvent args)
    {
        if (!args.Handled)
            args.Handled = TryHandlePullInteraction(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnFlippedPullAttempt(Entity<FlippedStructureComponent> ent, ref TablePullAttemptEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryStartFlip(ent, args.User, GetUnflipDelay(ent));
    }

    private TimeSpan GetUnflipDelay(Entity<FlippedStructureComponent> ent)
        => ent.Comp.UprightPrototype == null && TryComp<FlippableStructureComponent>(ent, out var flippable)
            ? flippable.UnflipDelay
            : ent.Comp.Delay;

    private bool TryHandlePullInteraction(Entity<FlippableStructureComponent> ent, EntityUid user)
    {
        if (HasComp<FlippedStructureComponent>(ent))
            return false;

        if (ent.Comp.FlippedPrototype == null && !Transform(ent).Anchored)
            return false;

        TryToggleTablePull(ent, user);
        return true;
    }

    public bool CanStartTablePull(Entity<FlippableStructureComponent> table, EntityUid user, float range = PullingSystem.PullRange)
        => (table.Comp.FlippedPrototype != null || Transform(table).Anchored) && CanFlip(table) &&
           !TerminatingOrDeleted(user) && _actionBlocker.CanInteract(user, table) &&
           (!TryComp<TablePullTargetComponent>(table, out var grabbed) || grabbed.Puller == user) &&
           TryComp<PullerComponent>(user, out var puller) && puller.Pulling == null &&
           (!puller.NeedsHands || _hands.TryGetEmptyHand(user, out _)) &&
           !_container.IsEntityInContainer(user) && _interaction.InRangeUnobstructed((user, null), (table.Owner, null), range);

    public bool TryToggleTablePull(Entity<FlippableStructureComponent> table, EntityUid user)
    {
        if (TryComp<TablePullerComponent>(user, out var current) && current.Table == table.Owner)
        {
            RemComp<TablePullerComponent>(user);
            _popup.PopupClient(Loc.GetString("structure-flip-pull-release", ("structure", table.Owner)), table, user);
            return true;
        }

        if (!CanStartTablePull(table, user))
            return false;

        RemComp<TablePullerComponent>(user);
        var pull = EnsureComp<TablePullerComponent>(user);
        pull.Table = table.Owner;
        pull.StartPosition = Transform(user).Coordinates;
        pull.AttemptSeed = unchecked((int) _timing.CurTick.Value);
        Dirty(user, pull);
        var target = EnsureComp<TablePullTargetComponent>(table);
        target.Puller = user;
        Dirty(table, target);
        _pullAnimation.TryPlayPullAnimation(user, table);
        _popup.PopupClient(Loc.GetString("structure-flip-pull-start", ("structure", table.Owner)), table, user);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnTablePullerShutdown(Entity<TablePullerComponent> ent, ref ComponentShutdown args)
    {
        var doAfter = ent.Comp.FlipDoAfter;
        ent.Comp.FlipDoAfter = null;
        _doAfter.Cancel(doAfter);

        if (!TryComp<TablePullTargetComponent>(ent.Comp.Table, out var target) || target.Puller != ent.Owner)
            return;

        _pullAnimation.TryStopPullAnimation(ent.Owner, ent.Comp.Table);
        RemComp<TablePullTargetComponent>(ent.Comp.Table);
    }

    [SubscribeLocalEvent]
    private void OnTablePullerMove(Entity<TablePullerComponent> ent, ref MoveEvent args)
    {
        if (args.OnlyRotation || _timing.ApplyingState || TerminatingOrDeleted(ent))
            return;

        TryFlipPulledTable(ent, args.NewPosition);
    }

    public bool TryFlipPulledTable(Entity<TablePullerComponent> pull, EntityCoordinates newPosition)
    {
        if (pull.Comp.FlipDoAfter != null)
            return false;

        if (!Exists(pull.Comp.StartPosition.EntityId) || !Exists(newPosition.EntityId) ||
            !TryComp<FlippableStructureComponent>(pull.Comp.Table, out var table) ||
            !CanStartTablePull((pull.Comp.Table, table), pull.Owner, SharedInteractionSystem.InteractionRange))
        {
            RemComp<TablePullerComponent>(pull);
            return false;
        }

        var oldMap = _transform.ToMapCoordinates(pull.Comp.StartPosition);
        var newMap = _transform.ToMapCoordinates(newPosition);
        var direction = newMap.Position - oldMap.Position;
        if (oldMap.MapId != newMap.MapId || direction.LengthSquared() > 1f)
        {
            RemComp<TablePullerComponent>(pull);
            return false;
        }

        if (direction.LengthSquared() < TablePullMoveDistance * TablePullMoveDistance)
            return false;

        var target = pull.Comp.Table;
        if (!CanPullFlipInto((target, table), direction))
        {
            RemComp<TablePullerComponent>(pull);
            _popup.PopupClient(Loc.GetString("structure-flip-pull-blocked"), target, pull.Owner);
            return false;
        }

        if (DeterministicRandom.Prob(table.PullImmediateChance, GetNetEntity(pull.Owner).Id,
                GetNetEntity(target).Id, pull.Comp.AttemptSeed))
        {
            RemComp<TablePullerComponent>(pull);
            FlipPulledStructure((target, table), pull.Owner, direction);
            return true;
        }

        var args = new DoAfterArgs(EntityManager, pull.Owner, table.Delay,
            new PulledStructureFlipDoAfterEvent(direction), target, target: target)
        {
            BreakOnDamage = true,
            BreakOnMove = false,
            NeedHand = true,
            NeedAnyFreeHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        pull.Comp.FlipDoAfter = id;
        return true;
    }

    [SubscribeLocalEvent]
    private void OnPulledStructureFlipDoAfter(Entity<FlippableStructureComponent> ent, ref PulledStructureFlipDoAfterEvent args)
        => TryFinishPulledStructureFlip(ent, args);

    private bool CanFinishPulledStructureFlip(Entity<FlippableStructureComponent> ent, PulledStructureFlipDoAfterEvent args)
        => !args.Cancelled && !args.Handled &&
           CanStartTablePull(ent, args.User, SharedInteractionSystem.InteractionRange) &&
           CanPullFlipInto(ent, args.Direction);

    private bool TryFinishPulledStructureFlip(Entity<FlippableStructureComponent> ent, PulledStructureFlipDoAfterEvent args)
    {
        if (!TryComp<TablePullerComponent>(args.User, out var pull) ||
            pull.Table != ent.Owner || pull.FlipDoAfter != args.DoAfter.Id)
            return false;

        pull.FlipDoAfter = null;
        var canFlip = CanFinishPulledStructureFlip(ent, args);
        RemComp<TablePullerComponent>(args.User);
        if (!canFlip)
            return false;

        FlipPulledStructure(ent, args.User, args.Direction);
        args.Handled = true;
        return true;
    }

    private void FlipPulledStructure(Entity<FlippableStructureComponent> ent, EntityUid user, Vector2 direction)
    {
        if (ent.Comp.FlippedPrototype is { } prototype)
        {
            var xform = Transform(ent);
            var parentRotation = _transform.GetWorldRotation(xform) - xform.LocalRotation;
            var rotation = (direction.ToWorldAngle() - parentRotation).GetCardinalDir().ToAngle();
            Swap(ent, prototype, rotation, user);
        }
        else
        {
            var tilt = direction.X > 0 ? Angle.FromDegrees(-90) : Angle.FromDegrees(90);
            if (HasComp<VendingMachineComponent>(ent) && TryGetFallTile(ent, direction, out var grid, out var bounds))
            {
                CrushEntitiesInFallTile(ent, user, grid, bounds);
            }
            FlipInPlace(ent, user, fallTowards: true, predictedBy: user, tiltOverride: tilt);
        }
    }

    private bool TryGetFallTile(EntityUid uid, Vector2 direction, out EntityUid grid, out Box2 bounds)
    {
        grid = default;
        bounds = default;
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || direction == Vector2.Zero)
            return false;

        grid = gridUid;
        var gridRotation = _transform.GetWorldRotation(grid);
        var localDirection = (-gridRotation).RotateVec(direction);
        localDirection = MathF.Abs(localDirection.X) >= MathF.Abs(localDirection.Y)
            ? new Vector2(MathF.Sign(localDirection.X), 0f)
            : new Vector2(0f, MathF.Sign(localDirection.Y));
        var position = _transform.ToCoordinates(grid, _transform.GetMapCoordinates(uid)).Position;
        bounds = Box2.CenteredAround(position + localDirection, new Vector2(0.9f, 0.9f));
        return true;
    }

    private bool CanPullFlipInto(Entity<FlippableStructureComponent> ent, Vector2 direction)
    {
        if (ent.Comp.FlippedPrototype != null || !HasComp<VendingMachineComponent>(ent))
            return true;

        if (!TryGetFallTile(ent, direction, out var grid, out var bounds))
            return false;

        var entities = new HashSet<EntityUid>();
        _lookup.GetLocalEntitiesIntersecting(grid, bounds, entities, flags: LookupFlags.Static);
        foreach (var other in entities)
        {
            if (other == ent.Owner || HasComp<MobStateComponent>(other) ||
                !TryComp<PhysicsComponent>(other, out var body) || !body.Hard || !body.CanCollide)
                continue;

            if ((body.CollisionLayer & (int)(CollisionGroup.Impassable | CollisionGroup.MidImpassable)) != 0)
                return false;
        }

        return true;
    }

    private void CrushEntitiesInFallTile(Entity<FlippableStructureComponent> ent, EntityUid user, EntityUid grid, Box2 bounds)
    {
        if (!_net.IsServer || ent.Comp.CrushDamage is not { } damage)
            return;

        var entities = new HashSet<EntityUid>();
        _lookup.GetLocalEntitiesIntersecting(grid, bounds, entities, flags: LookupFlags.Dynamic | LookupFlags.Sundries);
        var crushed = false;
        foreach (var victim in entities)
        {
            if (victim == user || !HasComp<MobStateComponent>(victim) || TerminatingOrDeleted(victim))
                continue;

            CrushVictim(ent, victim, damage);
            crushed = true;
        }

        if (crushed)
            _audio.PlayPvs(ent.Comp.CrushSound, ent);
    }

    [SubscribeLocalEvent]
    private void OnGetFlipVerbs(Entity<FlippableStructureComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        if (!CanFlip(ent))
            return;

        var user = args.User;
        if (_container.IsEntityInContainer(user))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => TryStartFlip(ent.Owner, user, ent.Comp.Delay),
            Text = Loc.GetString("structure-flip-verb-flip"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/rotate_cw.svg.192dpi.png")),
            DoContactInteraction = true,
            Priority = -1,
        });
    }

    [SubscribeLocalEvent]
    private void OnGetUnflipVerbs(Entity<FlippedStructureComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var delay = GetUnflipDelay(ent);

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => TryStartFlip(ent.Owner, user, delay),
            Text = Loc.GetString("structure-flip-verb-unflip"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/rotate_ccw.svg.192dpi.png")),
            DoContactInteraction = true,
            Priority = -1,
        });
    }

    public bool CanStartFlip(EntityUid target, EntityUid user)
        => !TerminatingOrDeleted(user) && !_container.IsEntityInContainer(user) &&
           (HasComp<FlippedStructureComponent>(target) ? CanUnflip(target) : CanFlip(target));

    public bool TryStartFlip(EntityUid target, EntityUid user, TimeSpan delay)
    {
        if (!CanStartFlip(target, user))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, delay, new StructureFlipDoAfterEvent(), target, target: target)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnFlipDoAfter(Entity<FlippableStructureComponent> ent, ref StructureFlipDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = TryFlip(ent.AsNullable(), args.User, predicted: true);
    }

    [SubscribeLocalEvent]
    private void OnUnflipDoAfter(Entity<FlippedStructureComponent> ent, ref StructureFlipDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = TryUnflip(ent.AsNullable(), args.User);
    }

    /// <summary>
    /// Tips a structure away from the entity that pushed it.
    /// </summary>
    public bool TryFlip(Entity<FlippableStructureComponent?> ent, EntityUid source, bool predicted = false)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !CanFlip(ent))
            return false;

        EntityUid? predictedBy = predicted ? source : null;
        if (ent.Comp.FlippedPrototype is { } flipped)
            Swap(ent, flipped, GetRotationTowards(ent, source, Transform(ent)), predictedBy);
        else
            FlipInPlace((ent.Owner, ent.Comp), source, fallTowards: false, predictedBy);

        return true;
    }

    // Открытый шкаф меняет слои столкновений, поэтому перед опрокидыванием его нужно закрыть.
    private bool CanFlip(EntityUid uid) =>
        !TerminatingOrDeleted(uid) && !HasComp<FlippedStructureComponent>(uid) &&
        (!TryComp<EntityStorageComponent>(uid, out var storage) || !storage.Open);

    public bool CanUnflip(Entity<FlippedStructureComponent?> ent)
        => Resolve(ent, ref ent.Comp, false) && !TerminatingOrDeleted(ent);

    public bool TryUnflip(Entity<FlippedStructureComponent?> ent, EntityUid? user = null)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !CanUnflip(ent))
            return false;

        if (ent.Comp.UprightPrototype is { } upright)
            Swap(ent.Owner, upright, Angle.Zero, user);
        else
            UnflipInPlace((ent.Owner, ent.Comp));

        return true;
    }

    private void Swap(EntityUid target, EntProtoId prototype, Angle rotation, EntityUid? predictedBy)
    {
        var xform = Transform(target);
        var coordinates = xform.Coordinates;
        var wasAnchored = xform.Anchored;

        DamageSpecifier? damage = null;
        if (TryComp<DamageableComponent>(target, out var damageComp) && _damageable.GetAllDamage((target, damageComp)) is { } oldDamage)
            damage = new DamageSpecifier(oldDamage);

        _audio.PlayPredicted(_flipSound, target, predictedBy);

        PredictedDel((target, null, null));

        var replacement = PredictedSpawnAtPosition(prototype, coordinates);
        _transform.SetLocalRotation(replacement, rotation);

        var transform = Transform(replacement);
        if (!transform.Anchored && wasAnchored)
            _transform.AnchorEntity(replacement, transform);
        else if (transform.Anchored && !wasAnchored)
            _transform.Unanchor(replacement);

        if (damage != null && HasComp<DamageableComponent>(replacement))
            _damageable.SetDamage(replacement, damage);
    }

    private Angle GetRotationTowards(EntityUid target, EntityUid user, TransformComponent xform)
    {
        var targetPos = _transform.GetMapCoordinates(target);
        var userPos = _transform.GetMapCoordinates(user);

        if (targetPos.MapId != userPos.MapId)
            return Angle.Zero;

        var offset = userPos.Position - targetPos.Position;

        if (offset.LengthSquared() < 0.01f)
            return Angle.Zero;

        var worldAngle = offset.ToWorldAngle();
        var parentRotation = _transform.GetWorldRotation(xform) - xform.LocalRotation;

        return (worldAngle - parentRotation).GetCardinalDir().ToAngle();
    }

    private void FlipInPlace(Entity<FlippableStructureComponent> ent, EntityUid pivot, bool fallTowards, EntityUid? predictedBy, Angle? tiltOverride = null)
    {
        var flipped = EnsureComp<FlippedStructureComponent>(ent);
        flipped.UprightPrototype = null;

        // Поворачиваем спрайт и форму столкновения в одну сторону.
        var tilt = GetTiltAwayFrom(ent, pivot);
        if (tiltOverride != null)
            tilt = tiltOverride.Value;
        else if (fallTowards)
            tilt = -tilt;

        if (TryComp<FixturesComponent>(ent, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                if (!fixture.Hard)
                    continue;

                flipped.SavedFixtures[id] = (fixture.CollisionLayer, fixture.CollisionMask);
                _physics.SetCollisionLayer(ent, id, fixture, ent.Comp.FlippedLayer, fixtures);
                _physics.SetCollisionMask(ent, id, fixture, ent.Comp.FlippedMask, fixtures);

                if (fixture.Shape is PolygonShape poly)
                {
                    var upright = poly.Vertices;
                    flipped.SavedShapes[id] = [.. upright];
                    _physics.SetVertices(ent, id, fixture, poly, GetFlippedVertices(ent.Comp, upright, tilt), fixtures);
                }
            }
        }

        if (!HasComp<ClimbableComponent>(ent))
        {
            AddComp<ClimbableComponent>(ent);
            flipped.AddedClimbable = true;
        }

        if (!HasComp<ProjectileCoverComponent>(ent))
        {
            var cover = AddComp<ProjectileCoverComponent>(ent);
            _cover.SetBlockChance((ent, cover), ent.Comp.CoverChance);
            flipped.AddedCover = true;
        }

        SharedApcPowerReceiverComponent? receiver = null;
        if (ent.Comp.DisablePower && _power.ResolveApc(ent, ref receiver))
        {
            flipped.WasPowerDisabled = receiver.PowerDisabled;
            _power.SetPowerDisabled(ent, true, receiver);
        }

        Dirty(ent, flipped);

        _appearance.SetData(ent, FlippedStructureVisuals.Tilt, tilt);

        if (predictedBy != null)
            _audio.PlayPredicted(_flipSound, ent, predictedBy);
        else
            _audio.PlayPvs(_flipSound, ent);
    }

    private void UnflipInPlace(Entity<FlippedStructureComponent> ent)
    {
        if (TryComp<FixturesComponent>(ent, out var fixtures))
        {
            foreach (var (id, (layer, mask)) in ent.Comp.SavedFixtures)
            {
                if (!fixtures.Fixtures.TryGetValue(id, out var fixture))
                    continue;

                _physics.SetCollisionLayer(ent, id, fixture, layer, fixtures);
                _physics.SetCollisionMask(ent, id, fixture, mask, fixtures);
            }

            foreach (var (id, vertices) in ent.Comp.SavedShapes)
            {
                if (fixtures.Fixtures.TryGetValue(id, out var fixture) && fixture.Shape is PolygonShape poly)
                    _physics.SetVertices(ent, id, fixture, poly, vertices, fixtures);
            }
        }

        if (ent.Comp.AddedClimbable)
            RemComp<ClimbableComponent>(ent);

        if (ent.Comp.AddedCover)
            RemComp<ProjectileCoverComponent>(ent);

        if (ent.Comp.WasPowerDisabled is { } wasDisabled)
            _power.SetPowerDisabled(ent, wasDisabled);

        _appearance.RemoveData(ent, FlippedStructureVisuals.Tilt);
        RemComp<FlippedStructureComponent>(ent);
    }

    private static Vector2[] GetFlippedVertices(FlippableStructureComponent comp, Vector2[] upright, Angle tilt)
    {
        if (comp.FlippedBounds is { } bounds)
            return [bounds.BottomLeft, bounds.BottomRight, bounds.TopRight, bounds.TopLeft];

        var turned = new Vector2[upright.Length];
        for (var i = 0; i < upright.Length; i++)
            turned[i] = tilt.RotateVec(upright[i]);

        return turned;
    }

    [SubscribeLocalEvent]
    private void OnFlippedOpenAttempt(Entity<FlippedStructureComponent> ent, ref StorageOpenAttemptEvent args)
    {
        if (args.Cancelled || ent.Comp.UprightPrototype != null)
            return;

        // Запертый внутри персонаж поднимает шкаф при выходе.
        if (_container.TryGetContainingContainer(args.User, out var container) && container.Owner == ent.Owner)
        {
            TryUnflip(ent.AsNullable(), args.User);
            return;
        }

        args.Cancelled = true;
        if (!args.Silent)
            _popup.PopupClient(Loc.GetString("structure-flip-storage-tipped", ("structure", ent.Owner)), ent, args.User);
    }

    private Angle GetTiltAwayFrom(EntityUid target, EntityUid user)
    {
        var targetPos = _transform.GetWorldPosition(target);
        var userPos = _transform.GetWorldPosition(user);

        return userPos.X > targetPos.X
            ? Angle.FromDegrees(90)
            : Angle.FromDegrees(-90);
    }

    [SubscribeLocalEvent]
    private void OnStartCollide(Entity<FlippableStructureComponent> ent, ref StartCollideEvent args)
        => TryToppleFromCollision(ent, args);

    private bool CanToppleFromCollision(Entity<FlippableStructureComponent> ent, StartCollideEvent args, out float chance)
    {
        chance = 0f;
        if (_net.IsClient)
            return false;

        if (ent.Comp.CrushDamage == null
            || ent.Comp.FlippedPrototype != null
            || !args.OurFixture.Hard
            || !args.OtherFixture.Hard
            || HasComp<FlippedStructureComponent>(ent))
            return false;

        var victim = args.OtherEntity;

        if (!HasComp<MobStateComponent>(victim))
            return false;

        if (TryComp<ClimbingComponent>(victim, out var climbing) && climbing.IsClimbing)
            return false;

        var speed = (args.OtherBody.LinearVelocity - args.OurBody.LinearVelocity).Length();
        if (speed > ent.Comp.ImpactTopplingSpeed)
            chance = 1f;

        if (HasComp<KnockedDownComponent>(victim) && speed >= ent.Comp.SlipMinSpeed)
            chance = MathF.Max(chance, ent.Comp.SlipTopplingChance);

        if (TryComp<UnluckyComponent>(victim, out var unlucky))
            chance = MathF.Max(chance, unlucky.TopplingChance);

        return chance > 0f && CanToppleOnto(ent, victim);
    }

    private bool TryToppleFromCollision(Entity<FlippableStructureComponent> ent, StartCollideEvent args)
    {
        if (!CanToppleFromCollision(ent, args, out var chance) || !_random.Prob(chance))
            return false;

        ToppleOnto(ent.AsNullable(), args.OtherEntity);
        return true;
    }

    private bool CanToppleOnto(Entity<FlippableStructureComponent> ent, EntityUid victim)
        => !TerminatingOrDeleted(victim) && ent.Comp.CrushDamage != null && CanFlip(ent);

    /// <summary>
    /// Topples flippable structure on entity, damages victim and knock it down
    /// </summary>
    public void ToppleOnto(Entity<FlippableStructureComponent?> ent, EntityUid victim)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        if (!CanToppleOnto((ent.Owner, ent.Comp), victim) || ent.Comp.CrushDamage is not { } damage)
            return;

        FlipInPlace((ent.Owner, ent.Comp), victim, fallTowards: true, predictedBy: null);
        CrushVictim((ent.Owner, ent.Comp), victim, damage);
        _audio.PlayPvs(ent.Comp.CrushSound, victim);
    }

    private void CrushVictim(Entity<FlippableStructureComponent> ent, EntityUid victim, DamageSpecifier damage)
    {
        _damageable.TryChangeDamage(victim, damage, origin: ent);
        _stun.TryKnockdown(victim, ent.Comp.CrushKnockdown, refresh: true);
        if (HasComp<VendingMachineComponent>(ent))
            _crushedAppearance.Apply(victim, ent.Comp.CrushVisualDuration);

        _popup.PopupEntity(Loc.GetString("structure-flip-topple-victim", ("structure", ent.Owner)),
            victim, victim, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("structure-flip-topple-others", ("structure", ent.Owner), ("victim", victim)),
            victim, Filter.PvsExcept(victim), true, PopupType.MediumCaution);
    }
}

[Serializable, NetSerializable]
public sealed partial class StructureFlipDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class PulledStructureFlipDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public Vector2 Direction;

    private PulledStructureFlipDoAfterEvent() { }

    public PulledStructureFlipDoAfterEvent(Vector2 direction) => Direction = direction;

    public override DoAfterEvent Clone() => new PulledStructureFlipDoAfterEvent(Direction);
}
