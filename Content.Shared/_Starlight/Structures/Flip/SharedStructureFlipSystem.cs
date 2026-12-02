using Content.Shared._Starlight.Weapons.Cover.Components;
using Content.Shared._Starlight.Weapons.Cover.Systems;
using Content.Shared._Starlight.Traits.Unlucky;
using Content.Shared._Sunrise.Movement.Pulling;
using Content.Shared.Climbing.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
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

    private const float TablePullMoveDistance = 0.15f;

    private static readonly SoundSpecifier _flipSound =
        new SoundCollectionSpecifier("MetalThud") { Params = AudioParams.Default.WithVariation(0.125f) };

    [SubscribeLocalEvent]
    private void OnTablePullAttempt(Entity<FlippableStructureComponent> ent, ref TablePullAttemptEvent args)
    {
        if (ent.Comp.FlippedPrototype == null)
            return;

        args.Handled = true;
        TryToggleTablePull(ent, args.User);
    }

    public bool CanStartTablePull(Entity<FlippableStructureComponent> table, EntityUid user, float range = PullingSystem.PullRange)
        => table.Comp.FlippedPrototype != null && CanFlip(table) &&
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

        var tableUid = pull.Comp.Table;
        var xform = Transform(tableUid);
        var parentRotation = _transform.GetWorldRotation(xform) - xform.LocalRotation;
        var rotation = (direction.ToWorldAngle() - parentRotation).GetCardinalDir().ToAngle();
        RemComp<TablePullerComponent>(pull);
        Swap(tableUid, table.FlippedPrototype!.Value, rotation, pull.Owner);
        return true;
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

        var delay = ent.Comp.UprightPrototype == null && TryComp<FlippableStructureComponent>(ent, out var flippable)
            ? flippable.UnflipDelay
            : ent.Comp.Delay;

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

    private void FlipInPlace(Entity<FlippableStructureComponent> ent, EntityUid pivot, bool fallTowards, EntityUid? predictedBy)
    {
        var flipped = EnsureComp<FlippedStructureComponent>(ent);
        flipped.UprightPrototype = null;

        // Поворачиваем спрайт и форму столкновения в одну сторону.
        var tilt = GetTiltAwayFrom(ent, pivot);
        if (fallTowards)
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
    {
        if (_net.IsClient)
            return;

        if (ent.Comp.CrushDamage == null
            || ent.Comp.FlippedPrototype != null
            || !args.OurFixture.Hard
            || !args.OtherFixture.Hard
            || HasComp<FlippedStructureComponent>(ent))
            return;

        var victim = args.OtherEntity;

        if (!HasComp<MobStateComponent>(victim))
            return;

        if (TryComp<ClimbingComponent>(victim, out var climbing) && climbing.IsClimbing)
            return;

        var chance = 0f;

        if (HasComp<KnockedDownComponent>(victim) && args.OtherBody.LinearVelocity.Length() >= ent.Comp.SlipMinSpeed)
            chance = ent.Comp.SlipTopplingChance;

        if (TryComp<UnluckyComponent>(victim, out var unlucky))
            chance = MathF.Max(chance, unlucky.TopplingChance);

        if (chance <= 0f || !_random.Prob(chance))
            return;

        ToppleOnto(ent.AsNullable(), victim);
    }

    /// <summary>
    /// Topples flippable structure on entity, damages victim and knock it down
    /// </summary>
    public void ToppleOnto(Entity<FlippableStructureComponent?> ent, EntityUid victim)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        if (ent.Comp.CrushDamage is not { } damage || !CanFlip(ent))
            return;

        FlipInPlace((ent.Owner, ent.Comp), victim, fallTowards: true, predictedBy: null);

        _damageable.TryChangeDamage(victim, damage, origin: ent);
        _stun.TryKnockdown(victim, ent.Comp.CrushKnockdown, refresh: true);
        _audio.PlayPvs(ent.Comp.CrushSound, victim);

        _popup.PopupEntity(Loc.GetString("structure-flip-topple-victim", ("structure", ent.Owner)),
            victim, victim, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("structure-flip-topple-others", ("structure", ent.Owner), ("victim", victim)),
            victim, Filter.PvsExcept(victim), true, PopupType.MediumCaution);
    }
}

[Serializable, NetSerializable]
public sealed partial class StructureFlipDoAfterEvent : SimpleDoAfterEvent;
