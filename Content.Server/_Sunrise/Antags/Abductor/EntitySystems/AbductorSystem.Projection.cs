using System.Numerics;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.Changeling.Systems;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Interaction;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Antags.Abductor;

public sealed partial class AbductorSystem
{
    [Dependency] private ChangelingFleshClothingSystem _projectionClothing = default!;
    [Dependency] private SharedPhysicsSystem _projectionPhysics = default!;

    private static readonly Dictionary<string, EntProtoId> ProjectionClothing = new()
    {
        ["shoes"] = "AbductorProjectionClothingFeet",
        ["jumpsuit"] = "AbductorProjectionClothingInner",
        ["outerClothing"] = "AbductorProjectionClothingOuter",
        ["gloves"] = "AbductorProjectionClothingGloves",
        ["neck"] = "AbductorProjectionClothingNeck",
        ["mask"] = "AbductorProjectionClothingMask",
        ["eyes"] = "AbductorProjectionClothingEyes",
        ["ears"] = "AbductorProjectionClothingEars",
        ["head"] = "AbductorProjectionClothingHead",
        ["suitstorage"] = "AbductorProjectionClothingSuitStorage",
        ["belt"] = "AbductorProjectionClothingBelt",
        ["back"] = "AbductorProjectionClothingBack",
    };

    private void InitializeVestProjection()
    {
        SubscribeLocalEvent<AbductorDisguisedComponent, DamageDealtEvent>(OnDisguisedDamaged);
        SubscribeLocalEvent<AbductorDisguisedComponent, EntityTerminatingEvent>(OnDisguisedTerminating);
        SubscribeLocalEvent<AbductorProjectionComponent, IsEquippingTargetAttemptEvent>(OnProjectionEquipAttempt);
        SubscribeLocalEvent<AbductorProjectionComponent, InteractUsingEvent>(OnProjectionInteractUsing);
        SubscribeLocalEvent<AbductorProjectionComponent, EntityTerminatingEvent>(OnProjectionTerminating);
        SubscribeLocalEvent<AbductorVestComponent, ClothingGotUnequippedEvent>(OnProjectionVestUnequipped);
        SubscribeLocalEvent<AbductorVestComponent, ComponentShutdown>(OnProjectionVestShutdown);
    }

    private void OnDisguisedDamaged(Entity<AbductorDisguisedComponent> ent, ref DamageDealtEvent args)
    {
        foreach (var amount in args.Damage.DamageDict.Values)
        {
            if (amount <= 0)
                continue;
            RemoveVestProjection(ent.Owner, true);
            break;
        }
    }

    private void OnDisguisedTerminating(Entity<AbductorDisguisedComponent> ent, ref EntityTerminatingEvent args)
        => RemoveVestProjection(ent.Owner, false);

    private void OnProjectionEquipAttempt(Entity<AbductorProjectionComponent> ent, ref IsEquippingTargetAttemptEvent args)
        => args.Cancel();

    private void OnProjectionTerminating(Entity<AbductorProjectionComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp<AbductorDisguisedComponent>(ent.Comp.Wearer, out var disguised)
            && disguised.Projection == ent.Owner)
            RemoveVestProjection(ent.Comp.Wearer, false);
    }

    private void OnProjectionInteractUsing(Entity<AbductorProjectionComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Exists(ent.Comp.Wearer))
            return;
        _gizmoInteraction.UserInteraction(args.User, new EntityCoordinates(ent.Comp.Wearer, Vector2.Zero), ent.Comp.Wearer);
        args.Handled = true;
    }

    private void OnProjectionVestUnequipped(Entity<AbductorVestComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        if (ent.Comp.SelectAppearanceAction is { } action)
        {
            _actions.RemoveAction(args.Wearer, action);
            ent.Comp.SelectAppearanceAction = null;
        }
        RemoveVestProjection(args.Wearer, false);
        UpdateAgentScientistArmorAction(args.Wearer, ent.Owner);
    }

    private void OnProjectionVestShutdown(Entity<AbductorVestComponent> ent, ref ComponentShutdown args)
    {
        var wearer = Transform(ent).ParentUid;
        RemoveVestProjection(wearer, false);
    }

    private bool TryToggleVestProjection(Entity<AbductorVestComponent> vest, EntityUid wearer)
    {
        if (HasComp<AbductorDisguisedComponent>(wearer))
        {
            RemoveVestProjection(wearer, false);
            return true;
        }

        if (vest.Comp.SelectedAppearance is not { } source || TerminatingOrDeleted(source)
            || HasComp<AbductorProjectionSourceComponent>(source)
            || vest.Comp.AppearanceSource is not { } scanner
            || !TryComp<AbductorGizmoComponent>(scanner, out var gizmo)
            || gizmo.ScanMap is not { } map || !Exists(map))
        {
            _popup.PopupEntity(Loc.GetString("abductor-projection-no-appearance"), wearer, wearer);
            return false;
        }

        var projection = SpawnAttachedTo("AbductorVestProjection", new EntityCoordinates(wearer, Vector2.Zero));
        var visual = Comp<AbductorProjectionComponent>(projection);
        visual.Source = source;
        visual.Wearer = wearer;
        Dirty(projection, visual);
        _gizmoMetadata.SetEntityName(projection, Name(source));
        _gizmoMetadata.SetEntityDescription(projection, Description(source));

        if (TryComp<InventoryComponent>(source, out var sourceInventory)
            && HasComp<InventoryComponent>(projection))
        {
            _inv.CopyComponent((source, sourceInventory), projection);
            _projectionClothing.SpawnAndTransformClothing(projection, source, ProjectionClothing);
        }

        _projectionPhysics.SetCanCollide(source, false);
        EnsureComp<AbductorProjectionSourceComponent>(source);
        var sourceContainer = _container.EnsureContainer<Container>(projection, "abductor-projection-source");
        sourceContainer.ShowContents = true;
        sourceContainer.OccludesLight = false;
        if (!_container.Insert(source, sourceContainer, force: true))
        {
            RemComp<AbductorProjectionSourceComponent>(source);
            QueueDel(projection);
            return false;
        }
        PauseProjectionSnapshot(source);

        var disguised = EnsureComp<AbductorDisguisedComponent>(wearer);
        disguised.Projection = projection;
        disguised.Vest = vest;
        disguised.Snapshot = source;
        disguised.SnapshotMap = map;
        Dirty(wearer, disguised);
        SetProjectionActionState(vest, true);
        return true;
    }

    private void PauseProjectionSnapshot(EntityUid entity)
    {
        _gizmoMetadata.SetEntityPaused(entity, true);
        var children = Transform(entity).ChildEnumerator;
        while (children.MoveNext(out var child))
            PauseProjectionSnapshot(child);
    }

    private void SetProjectionActionState(EntityUid vest, bool active)
    {
        if (TryComp<ToggleClothingComponent>(vest, out var clothing))
            _actions.SetToggled(clothing.ActionEntity, active);
    }

    private void RemoveVestProjection(EntityUid wearer, bool damaged)
    {
        if (!TryComp<AbductorDisguisedComponent>(wearer, out var disguise))
            return;

        var source = disguise.Snapshot;
        var projection = disguise.Projection;
        var map = disguise.SnapshotMap;
        var expired = disguise.SnapshotExpired;
        SetProjectionActionState(disguise.Vest, false);
        RemComp<AbductorDisguisedComponent>(wearer);
        if (Exists(source) && Exists(map))
        {
            if (_container.TryGetContainingContainer(source, out var container))
                _container.Remove(source, container, force: true, destination: new EntityCoordinates(map, Vector2.Zero));
            else
                _xformSys.SetCoordinates(source, new EntityCoordinates(map, Vector2.Zero));
            RemComp<AbductorProjectionSourceComponent>(source);
        }
        if (!TerminatingOrDeleted(projection))
            QueueDel(projection);
        if (expired && Exists(source))
            QueueDel(source);
        if (damaged)
            _audioSystem.PlayPvs(new SoundPathSpecifier("/Audio/Effects/glass_break1.ogg"), wearer);
    }
}
