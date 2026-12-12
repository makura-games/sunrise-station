using System.Numerics;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Antags.Abductor;

public sealed partial class AbductorSystem
{
    [Dependency] private SharedCloningSystem _gizmoCloning = default!;
    [Dependency] private SharedMapSystem _gizmoMaps = default!;
    [Dependency] private SharedInteractionSystem _gizmoInteraction = default!;
    [Dependency] private MetaDataSystem _gizmoMetadata = default!;

    private static readonly EntProtoId Monkey = "MobMonkey";
    private static readonly EntProtoId Kobold = "MobKobold";
    private static readonly EntProtoId InferiorVulpkanin = "MobInferiorVulpkanin";
    private static readonly ProtoId<CloningSettingsPrototype> GizmoCloneSettings = "ChangelingCloningSettings";
    private const int MaxGizmoScans = 5;
    private ulong _gizmoScanOrder;

    /// <summary>
    /// Возвращает сохранённые снимки в порядке сканирования, начиная с самого старого.
    /// </summary>
    public IReadOnlyList<EntityUid> GetGizmoAppearances(Entity<AbductorGizmoComponent> gizmo)
        => gizmo.Comp.ScannedAppearances;

    private void OnGizmoShutdown(Entity<AbductorGizmoComponent> ent, ref ComponentShutdown args)
    {
        foreach (var snapshot in ent.Comp.ScannedAppearances)
            InvalidateGizmoAppearance(snapshot);

        if (TryComp<MapComponent>(ent.Comp.ScanMap, out var map))
            _gizmoMaps.QueueDeleteMap(map.MapId);
    }

    private void OnEyeScan(AbductorGizmoScanActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryFindEyeGizmo(args.Performer, out var gizmo))
        {
            _popup.PopupEntity(Loc.GetString("abductor-gizmo-scan-not-in-pocket"), args.Performer, args.Performer);
            return;
        }

        if (TryScanAppearance(gizmo, args.Target, args.Performer, true))
            args.Handled = true;
    }

    private bool TryFindEyeGizmo(EntityUid user, out Entity<AbductorGizmoComponent> gizmo)
    {
        Entity<AbductorGizmoComponent>? held = null;
        if (_container.TryGetContainer(user, EyeGizmoContainer, out var container))
        {
            foreach (var item in container.ContainedEntities)
                ConsiderGizmo(item, ref held);
        }

        if (held is { } stored)
        {
            gizmo = stored;
            return true;
        }

        return TryFindGizmoInPockets(user, out gizmo);
    }

    private bool TryFindGizmoInPockets(EntityUid user, out Entity<AbductorGizmoComponent> gizmo, bool scanningOnly = false)
    {
        Entity<AbductorGizmoComponent>? best = null;
        foreach (var slot in new[] { "pocket1", "pocket2" })
        {
            if (_inv.TryGetSlotEntity(user, slot, out var item))
                ConsiderGizmo(item.Value, ref best, scanningOnly);
        }

        gizmo = best.GetValueOrDefault();
        return best.HasValue;
    }

    private void ConsiderGizmo(EntityUid item, ref Entity<AbductorGizmoComponent>? best, bool scanningOnly = false)
    {
        if (!TryComp<AbductorGizmoComponent>(item, out var component) || (scanningOnly && !component.ScanMode))
            return;

        if (best is not { } current
            || (component.ScannedAppearances.Count > 0
                && (current.Comp.ScannedAppearances.Count == 0
                    || component.LastAppearanceScanOrder > current.Comp.LastAppearanceScanOrder)))
            best = (item, component);
    }

    private bool CanScanAppearance(Entity<AbductorGizmoComponent> gizmo, EntityUid target, EntityUid user, bool remote)
    {
        if ((!remote && !gizmo.Comp.ScanMode) || !HasComp<AbductorScientistComponent>(user) || !HasComp<MobStateComponent>(target)
            || !_actionBlockerSystem.CanInteract(user, target)
            || !_actionBlockerSystem.CanInstrumentInteract(user, gizmo, target))
            return false;

        var proto = MetaData(target).EntityPrototype?.ID;
        if (!HasComp<HumanoidProfileComponent>(target)
            && (proto == null || (proto != Monkey.Id && proto != Kobold.Id && proto != InferiorVulpkanin.Id)))
            return false;

        var viewer = user;
        if (remote)
        {
            viewer = _mover.GetEffectiveMover(user);
            if (!IsUsersObservationEye(viewer, user) || !TryFindEyeGizmo(user, out var held) || held.Owner != gizmo.Owner)
                return false;
        }
        else if (!_hands.TryGetActiveItem(user, out var held) || held != gizmo.Owner)
            return false;

        return _gizmoInteraction.InRangeUnobstructed(viewer, target, range: 0f,
            collisionMask: remote ? CollisionGroup.None : CollisionGroup.Opaque);
    }

    /// <summary>
    /// Сохраняет снимок внешности и экипировки, удаляя самый старый при заполненном банке.
    /// </summary>
    public bool TryScanAppearance(Entity<AbductorGizmoComponent> gizmo, EntityUid target, EntityUid user, bool remote)
    {
        if (!CanScanAppearance(gizmo, target, user, remote))
            return false;

        if (gizmo.Comp.AppearanceTargets.ContainsValue(target))
        {
            _popup.PopupEntity(Loc.GetString("abductor-gizmo-scan-duplicate"), user, user);
            return false;
        }

        if (!TryComp<MapComponent>(gizmo.Comp.ScanMap, out var map))
        {
            var mapUid = _gizmoMaps.CreateMap(out _);
            _gizmoMaps.SetPaused(mapUid, true);
            gizmo.Comp.ScanMap = mapUid;
            map = Comp<MapComponent>(mapUid);
        }

        EntityUid? snapshot;
        if (HasComp<HumanoidProfileComponent>(target))
        {
            if (!_gizmoCloning.TryCloning(target, new MapCoordinates(Vector2.Zero, map.MapId), GizmoCloneSettings, out snapshot))
                return false;
        }
        else
        {
            var prototype = MetaData(target).EntityPrototype!.ID;
            snapshot = EntityManager.CreateEntityUninitialized(prototype, new EntityCoordinates(gizmo.Comp.ScanMap!.Value, Vector2.Zero));
            RemComp<GhostRoleComponent>(snapshot.Value);
            RemComp<GhostTakeoverAvailableComponent>(snapshot.Value);
            RemComp<HTNComponent>(snapshot.Value);
            EntityManager.InitializeAndStartEntity(snapshot.Value, map.MapId);
            Appearance.CopyData(target, snapshot.Value);
            _gizmoMetadata.SetEntityName(snapshot.Value, Name(target));
            _gizmoMetadata.SetEntityDescription(snapshot.Value, Description(target));
            if (HasComp<InventoryComponent>(target) && HasComp<InventoryComponent>(snapshot))
                _gizmoCloning.CopyEquipment(target, snapshot.Value, SlotFlags.WITHOUT_POCKET);
        }

        if (gizmo.Comp.ScannedAppearances.Count >= MaxGizmoScans)
        {
            gizmo.Comp.AppearanceTargets.Remove(gizmo.Comp.ScannedAppearances[0]);
            var oldest = gizmo.Comp.ScannedAppearances[0];
            if (!InvalidateGizmoAppearance(oldest, allowGrace: true))
                QueueDel(oldest);
            gizmo.Comp.ScannedAppearances.RemoveAt(0);
        }

        gizmo.Comp.ScannedAppearances.Add(snapshot.Value);
        gizmo.Comp.AppearanceTargets[snapshot.Value] = target;
        gizmo.Comp.LastAppearanceScanOrder = ++_gizmoScanOrder;
        if (_uiSystem.IsUiOpen(gizmo.Owner, AbductorGizmoUiKey.Disguises, user)
            && TryComp<ActorComponent>(user, out var actor))
        {
            _gizmoPvs.AddSessionOverride(snapshot.Value, actor.PlayerSession);
            UpdateGizmoDisguisesUi(gizmo, user);
        }
        UpdateLinkedAbductorConsoles(user);
        _popup.PopupEntity(Loc.GetString("abductor-gizmo-scan-success", ("target", target), ("count", gizmo.Comp.ScannedAppearances.Count)), user, user);
        return true;
    }
}
