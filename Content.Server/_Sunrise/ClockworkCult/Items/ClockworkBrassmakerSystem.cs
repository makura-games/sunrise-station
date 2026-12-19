using Content.Server.Materials;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Timing.Systems;
using Robust.Server.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Items;

/// <summary>
/// Управляет плавильщиками: собирает незакреплённые стальные предметы
/// и переплавляет их в листы небесной латуни.
/// </summary>
public sealed partial class ClockworkBrassmakerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;
    [Dependency] private MaterialStorageSystem _materialStorage = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<PhysicalCompositionComponent> _compositionQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<UnremoveableComponent> _unremoveableQuery = default!;
    [Dependency] private EntityQuery<RestrictedFactionEquipmentComponent> _restrictedQuery = default!;
    [Dependency] private EntityQuery<ClockworkStructureComponent> _structureQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<ClockworkSlabComponent> _slabQuery = default!;
    [Dependency] private EntityQuery<ClockworkShardComponent> _shardQuery = default!;
    [Dependency] private EntityQuery<IntegrationCogItemComponent> _cogQuery = default!;
    [Dependency] private EntityQuery<ClockworkBrassmakerComponent> _brassmakerQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _stackQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly List<EntityUid> _meltBuffer = new();
    private readonly HashSet<EntityUid> _collectLookupBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkBrassmakerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<ClockworkBrassmakerComponent, UseInHandEvent>(OnUseInHand);
    }

    private void OnAfterInteract(Entity<ClockworkBrassmakerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (TryCollect((ent.Owner, ent.Comp), args.User, args.Target, args.ClickLocation))
            args.Handled = true;
    }

    public bool TryCollect(Entity<ClockworkBrassmakerComponent?> brassmaker, EntityUid user, EntityUid? target, EntityCoordinates clickLocation)
    {
        if (!CanCollect(brassmaker, user))
            return false;

        if (!_brassmakerQuery.Resolve(brassmaker, ref brassmaker.Comp, false))
            return false;

        return DoCollect((brassmaker.Owner, brassmaker.Comp!), user, target, clickLocation);
    }

    public bool CanCollect(Entity<ClockworkBrassmakerComponent?> brassmaker, EntityUid user, bool quiet = false)
    {
        if (!_brassmakerQuery.Resolve(brassmaker, ref brassmaker.Comp, false))
            return false;

        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-not-cultist"), brassmaker.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (_container.TryGetContainer(brassmaker.Owner, brassmaker.Comp.StorageContainerId, out var container)
            && container.ContainedEntities.Count >= brassmaker.Comp.MaxCollectedItems)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-storage-full"), brassmaker.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private bool DoCollect(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user, EntityUid? target, EntityCoordinates clickLocation)
    {
        var container = _container.EnsureContainer<Container>(brassmaker.Owner, brassmaker.Comp.StorageContainerId);
        var collected = 0;

        if (target is { } directTarget && CanCollectItem(brassmaker.Comp, directTarget))
        {
            if (_container.Insert(directTarget, container))
                collected++;
        }
        else
        {
            _collectLookupBuffer.Clear();
            _lookup.GetEntitiesInRange(clickLocation, brassmaker.Comp.CollectRange, _collectLookupBuffer, LookupFlags.Dynamic | LookupFlags.Sundries);
            foreach (var candidate in _collectLookupBuffer)
            {
                if (container.ContainedEntities.Count >= brassmaker.Comp.MaxCollectedItems)
                    break;

                if (!CanCollectItem(brassmaker.Comp, candidate))
                    continue;

                if (_container.Insert(candidate, container))
                    collected++;
            }
        }

        if (collected <= 0)
            return false;

        _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-collected", ("count", collected)), brassmaker.Owner, user);
        return true;
    }

    private bool CanCollectItem(ClockworkBrassmakerComponent comp, EntityUid target)
    {
        if (!_itemQuery.HasComp(target) || _container.IsEntityInContainer(target))
            return false;

        if (_mobStateQuery.HasComp(target) ||
            _unremoveableQuery.HasComp(target) ||
            _restrictedQuery.HasComp(target) ||
            _structureQuery.HasComp(target) ||
            _vesselQuery.HasComp(target) ||
            _slabQuery.HasComp(target) ||
            _shardQuery.HasComp(target) ||
            _cogQuery.HasComp(target) ||
            _brassmakerQuery.HasComp(target))
            return false;

        if (_tag.HasTag(target, comp.BrassSheetTag))
            return false;

        if (_xformQuery.TryGetComponent(target, out var xform) && xform.Anchored)
            return false;

        if (!_compositionQuery.TryGetComponent(target, out var composition))
            return false;

        return composition.MaterialComposition.TryGetValue(comp.SteelMaterialId, out var steelAmount) && steelAmount > 0;
    }

    private void OnUseInHand(Entity<ClockworkBrassmakerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryProduceBrass(ent, args.User))
            args.Handled = true;
    }

    public bool TryProduceBrass(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user)
    {
        if (!CanProduceBrass(brassmaker, user))
            return false;

        DoProduceBrass(brassmaker, user);
        return true;
    }

    public bool CanProduceBrass(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-not-cultist"), brassmaker.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (_useDelay.IsDelayed(brassmaker.Owner))
        {
            if (!quiet)
            {
                var remainingSeconds = _useDelay.TryGetDelayInfo(brassmaker.Owner, out var delayInfo)
                    ? Math.Max(1, (int) Math.Ceiling((delayInfo.EndTime - _timing.CurTime).TotalSeconds))
                    : 1;
                _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-cooldown", ("seconds", remainingSeconds)), brassmaker.Owner, user, PopupType.Medium);
            }
            return false;
        }

        var isEmpty = !_container.TryGetContainer(brassmaker.Owner, brassmaker.Comp.StorageContainerId, out var container)
            || container.ContainedEntities.Count == 0;
        if (isEmpty && brassmaker.Comp.StoredSteel < brassmaker.Comp.SteelPerBrass)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-empty"), brassmaker.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private void DoProduceBrass(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user)
    {
        if (_container.TryGetContainer(brassmaker.Owner, brassmaker.Comp.StorageContainerId, out var container))
        {
            _meltBuffer.Clear();
            _meltBuffer.AddRange(container.ContainedEntities);

            foreach (var item in _meltBuffer)
            {
                if (_compositionQuery.TryGetComponent(item, out var comp) &&
                    comp.MaterialComposition.TryGetValue(brassmaker.Comp.SteelMaterialId, out var steelAmt) &&
                    steelAmt > 0)
                {
                    var multiplier = _stackQuery.TryGetComponent(item, out var stack) ? stack.Count : 1;
                    brassmaker.Comp.StoredSteel += steelAmt * multiplier;
                }

                QueueDel(item);
            }
        }

        var sheetsToProduce = brassmaker.Comp.StoredSteel / brassmaker.Comp.SteelPerBrass;
        brassmaker.Comp.StoredSteel %= brassmaker.Comp.SteelPerBrass;

        if (sheetsToProduce > 0)
        {
            var remaining = sheetsToProduce;

            // Дополняем существующую стопку латуни в руках до MaxBrassStack
            foreach (var held in _hands.EnumerateHeld(user))
            {
                if (remaining <= 0)
                    break;

                if (!_tag.HasTag(held, brassmaker.Comp.BrassSheetTag) || !_stackQuery.TryGetComponent(held, out var heldStack))
                    continue;

                var space = brassmaker.Comp.MaxBrassStack - heldStack.Count;
                if (space <= 0)
                    continue;

                var add = Math.Min(remaining, space);
                _stack.SetCount((held, heldStack), heldStack.Count + add);
                remaining -= add;
            }

            if (remaining > 0)
            {
                var coords = _transform.GetMoverCoordinates(user);
                var unitsPerSheet = GetMaterialUnitsPerSheet(brassmaker.Comp.BrassMaterialId);
                var spawnedStacks = _materialStorage.SpawnMultipleFromMaterial(
                    remaining * unitsPerSheet,
                    brassmaker.Comp.BrassMaterialId,
                    coords,
                    out var overflowMaterial);

                if (overflowMaterial > 0 && unitsPerSheet > 0)
                    brassmaker.Comp.StoredSteel += overflowMaterial * brassmaker.Comp.SteelPerBrass / unitsPerSheet;

                foreach (var stackUid in spawnedStacks)
                {
                    _hands.TryPickupAnyHand(user, stackUid);
                }
            }

            _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-produced-count", ("count", sheetsToProduce)), user, user);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-melted-partial", ("steel", brassmaker.Comp.StoredSteel), ("needed", brassmaker.Comp.SteelPerBrass)), user, user);
        }

        _useDelay.TryResetDelay(brassmaker.Owner);

        if (brassmaker.Comp.ProduceSound != null)
            _audio.PlayPvs(brassmaker.Comp.ProduceSound, user);
    }

    private int GetMaterialUnitsPerSheet(ProtoId<MaterialPrototype> materialId)
    {
        if (_proto.TryIndex(materialId, out var materialProto) &&
            materialProto.StackEntity is { } stackEntityId &&
            _proto.TryIndex(stackEntityId, out var stackProto) &&
            stackProto.TryComp<PhysicalCompositionComponent>(out var composition, EntityManager.ComponentFactory) &&
            composition.MaterialComposition.TryGetValue(materialId, out var units) &&
            units > 0)
        {
            return units;
        }

        return 100;
    }
}
