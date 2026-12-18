using Content.Server.Atmos.EntitySystems;
using Content.Server.Mind;
using Content.Server.Wires;
using Content.Shared._Sunrise;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Materials;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem
{
    private const int MaxRecallContainerDepth = 8;

    [Dependency] private MetaDataSystem _recallMeta = default!;
    [Dependency] private SharedStackSystem _recallStack = default!;
    [Dependency] private SharedBatterySystem _recallBattery = default!;
    [Dependency] private SharedMaterialStorageSystem _recallMaterialStorage = default!;
    [Dependency] private SharedStoreSystem _recallStore = default!;
    [Dependency] private SharedGunSystem _recallGuns = default!;
    [Dependency] private InventorySystem _recallInventory = default!;
    [Dependency] private SharedHandsSystem _recallHands = default!;
    [Dependency] private SharedStorageSystem _recallStorage = default!;
    [Dependency] private SharedEntityStorageSystem _recallEntityStorage = default!;
    [Dependency] private SharedCuffableSystem _recallCuffs = default!;
    [Dependency] private ItemSlotsSystem _recallItemSlots = default!;
    [Dependency] private SharedVisualBodySystem _recallVisualBody = default!;
    [Dependency] private SunriseHumanoidBodySystem _recallSunriseBody = default!;
    [Dependency] private SunriseHumanoidProfileSystem _recallSunriseProfile = default!;
    [Dependency] private SharedSubdermalImplantSystem _recallImplants = default!;
    [Dependency] private MindSystem _recallMind = default!;
    [Dependency] private IdentitySystem _recallIdentity = default!;
    [Dependency] private FlammableSystem _recallFlammable = default!;
    [Dependency] private GasTankSystem _recallGasTanks = default!;
    [Dependency] private SharedDoorSystem _recallDoors = default!;
    [Dependency] private WeldableSystem _recallWeldable = default!;
    [Dependency] private WiresSystem _recallWires = default!;

    [Dependency] private EntityQuery<ProjectileComponent> _recallProjectileQuery = default!;
    [Dependency] private EntityQuery<VirtualItemComponent> _recallVirtualItemQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _recallStackQuery = default!;
    [Dependency] private EntityQuery<BatteryComponent> _recallBatteryQuery = default!;
    [Dependency] private EntityQuery<MaterialStorageComponent> _recallMaterialStorageQuery = default!;
    [Dependency] private EntityQuery<SolutionManagerComponent> _recallSolutionManagerQuery = default!;
    [Dependency] private EntityQuery<SolutionComponent> _recallSolutionQuery = default!;
    [Dependency] private EntityQuery<StoreComponent> _recallStoreQuery = default!;
    [Dependency] private EntityQuery<RemoteStoreComponent> _recallRemoteStoreQuery = default!;
    [Dependency] private EntityQuery<BallisticAmmoProviderComponent> _recallBallisticQuery = default!;
    [Dependency] private EntityQuery<RevolverAmmoProviderComponent> _recallRevolverQuery = default!;
    [Dependency] private EntityQuery<ChamberMagazineAmmoProviderComponent> _recallChamberQuery = default!;
    [Dependency] private EntityQuery<CartridgeAmmoComponent> _recallCartridgeQuery = default!;
    [Dependency] private EntityQuery<InventoryComponent> _recallInventoryQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _recallHandsQuery = default!;
    [Dependency] private EntityQuery<StorageComponent> _recallStorageQuery = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _recallEntityStorageQuery = default!;
    [Dependency] private EntityQuery<CuffableComponent> _recallCuffsQuery = default!;
    [Dependency] private EntityQuery<ItemSlotsComponent> _recallItemSlotsQuery = default!;
    [Dependency] private EntityQuery<BodyComponent> _recallBodyQuery = default!;
    [Dependency] private EntityQuery<OrganComponent> _recallOrganQuery = default!;
    [Dependency] private EntityQuery<ImplantedComponent> _recallImplantedQuery = default!;
    [Dependency] private EntityQuery<SubdermalImplantComponent> _recallSubdermalImplantQuery = default!;
    [Dependency] private EntityQuery<MindContainerComponent> _recallMindContainerQuery = default!;
    [Dependency] private EntityQuery<MindComponent> _recallMindQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _recallHumanoidQuery = default!;
    [Dependency] private EntityQuery<VisualBodyComponent> _recallVisualBodyQuery = default!;
    [Dependency] private EntityQuery<SunriseHumanoidProfileComponent> _recallSunriseProfileQuery = default!;
    [Dependency] private EntityQuery<SunriseHumanoidBaseLayersComponent> _recallSunriseLayersQuery = default!;
    [Dependency] private EntityQuery<FlammableComponent> _recallFlammableQuery = default!;
    [Dependency] private EntityQuery<GasTankComponent> _recallGasTankQuery = default!;
    [Dependency] private EntityQuery<DoorComponent> _recallDoorQuery = default!;
    [Dependency] private EntityQuery<DoorBoltComponent> _recallDoorBoltQuery = default!;
    [Dependency] private EntityQuery<WeldableComponent> _recallWeldableQuery = default!;
    [Dependency] private EntityQuery<WiresComponent> _recallWiresQuery = default!;
    [Dependency] private EntityQuery<WiresPanelComponent> _recallWiresPanelQuery = default!;

    private readonly List<(string SlotId, EntityUid Item)> _slotCaptureBuffer = new();
    private readonly List<EntityUid> _ballisticRestoreBuffer = new();
    private readonly List<EntityUid?> _revolverRestoreBuffer = new();
    private readonly List<EntityUid> _attachmentBuffer = new();

    private void CaptureEntityTree(
        TemporalAnomalyFieldComponent field,
        EntityUid target,
        EntityCoordinates coordinates,
        TransformComponent targetTransform,
        bool capturedInContainer,
        int depth)
    {
        if (field.RecallSeen.Contains(target) || TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return;

        var snapshot = CaptureRecallState(target, coordinates, targetTransform, capturedInContainer);
        field.RecallSnapshots.Add(target, snapshot);
        field.RecallSeen.Add(target);

        if (snapshot.Body?.Organs != null)
        {
            foreach (var (organUid, _, _) in snapshot.Body.Organs)
                field.RecallSeen.Add(organUid);
        }

        if (snapshot.Body?.Implants != null)
        {
            foreach (var implantSnapshot in snapshot.Body.Implants)
                field.RecallSeen.Add(implantSnapshot.Uid);
        }

        if (depth >= MaxRecallContainerDepth)
            return;

        if (_recallInventoryQuery.TryComp(target, out var inventory))
        {
            var slotEnumerator = _recallInventory.GetSlotEnumerator((target, inventory));
            while (slotEnumerator.NextItem(out var item, out var slot))
            {
                (snapshot.InventorySlots ??= new()).Add((slot.Name, item));
                CaptureContainedChild(field, item, coordinates, depth + 1);
            }
        }

        if (_recallHandsQuery.TryComp(target, out var hands))
        {
            foreach (var handId in _recallHands.EnumerateHands((target, hands)))
            {
                if (!_recallHands.TryGetHeldItem((target, hands), handId, out var held, hideVirtualItems: true))
                    continue;

                (snapshot.HandItems ??= new()).Add((handId, held.Value));
                CaptureContainedChild(field, held.Value, coordinates, depth + 1);
            }
        }

        if (_recallStorageQuery.TryComp(target, out var storage))
        {
            foreach (var (item, location) in storage.StoredItems)
            {
                (snapshot.StorageItems ??= new()).Add((item, location));
                CaptureContainedChild(field, item, coordinates, depth + 1);
            }
        }

        if (_recallItemSlotsQuery.TryComp(target, out var itemSlots))
        {
            _recallItemSlots.CaptureRecallSlots((target, itemSlots), _slotCaptureBuffer);
            foreach (var (slotId, item) in _slotCaptureBuffer)
            {
                (snapshot.ItemSlots ??= new()).Add((slotId, item));
                CaptureContainedChild(field, item, coordinates, depth + 1);
            }
        }

        if (_recallEntityStorageQuery.TryComp(target, out var entityStorage))
        {
            snapshot.EntityStorageOpen = entityStorage.Open;
            foreach (var item in entityStorage.Contents.ContainedEntities)
            {
                (snapshot.EntityStorageItems ??= new()).Add(item);
                CaptureContainedChild(field, item, coordinates, depth + 1);
            }
        }

        if (_recallCuffsQuery.TryComp(target, out var cuffable))
        {
            foreach (var cuff in cuffable.Container.ContainedEntities)
            {
                (snapshot.CuffItems ??= new()).Add(cuff);
                CaptureContainedChild(field, cuff, coordinates, depth + 1);
            }
        }
    }

    private void CaptureContainedChild(
        TemporalAnomalyFieldComponent field,
        EntityUid item,
        EntityCoordinates rootCoordinates,
        int depth)
    {
        if (field.RecallSeen.Contains(item) ||
            TerminatingOrDeleted(item) ||
            EntityManager.IsQueuedForDeletion(item) ||
            _recallVirtualItemQuery.HasComp(item) ||
            !_pvsTransformQuery.TryComp(item, out var itemTransform))
            return;

        CaptureEntityTree(field, item, rootCoordinates, itemTransform, capturedInContainer: true, depth);
    }

    private void CaptureExtendedState(EntityUid target, MetaDataComponent meta, TemporalAnomalySnapshot snapshot)
    {
        snapshot.Prototype = meta.EntityPrototype?.ID;
        snapshot.RespawnEligible = snapshot.Prototype != null &&
                                   !_baseAnomalyQuery.HasComp(target) &&
                                   !_timeFieldQuery.HasComp(target) &&
                                   !_recallProjectileQuery.HasComp(target) &&
                                   !_recallDespawnQuery.HasComp(target) &&
                                   !_recallVirtualItemQuery.HasComp(target);
        if (snapshot.RespawnEligible)
        {
            snapshot.EntityName = meta.EntityName;
            snapshot.EntityDescription = meta.EntityDescription;
        }

        if (_recallStackQuery.TryComp(target, out var stack))
            snapshot.StackCount = stack.Count;

        if (_recallBatteryQuery.TryComp(target, out var battery))
            snapshot.BatteryCharge = _recallBattery.GetCharge((target, battery));

        if (_recallMaterialStorageQuery.TryComp(target, out var materialStorage))
            snapshot.Materials = new Dictionary<ProtoId<MaterialPrototype>, int>(materialStorage.Storage);

        CaptureSolutions(target, snapshot);

        if (_recallStore.TryGetStore(target, out var store))
            snapshot.Store = CaptureStoreSnapshot(store.Value);

        if (_recallCartridgeQuery.TryComp(target, out var cartridge))
            snapshot.CartridgeSpent = cartridge.Spent;

        if (_recallBallisticQuery.TryComp(target, out var ballistic))
        {
            var ballisticEntities = new List<(EntityUid Uid, EntProtoId? Prototype, bool Spent)>();
            _recallGuns.CaptureBallisticRecallState((target, ballistic), out var unspawnedCount, ballisticEntities);
            bool? boltClosed = _recallChamberQuery.TryComp(target, out var chamber) ? chamber.BoltClosed : null;
            snapshot.Ballistic = new TemporalBallisticSnapshot
            {
                UnspawnedCount = unspawnedCount,
                BoltClosed = boltClosed,
                Entities = ballisticEntities,
            };
        }

        if (_recallRevolverQuery.TryComp(target, out var revolver))
        {
            var revolverSlots = new List<(EntityUid? Uid, EntProtoId? Prototype, bool Spent)>();
            _recallGuns.CaptureRevolverRecallState((target, revolver), out var currentIndex, out var chambers, revolverSlots);
            snapshot.Revolver = new TemporalRevolverSnapshot
            {
                CurrentIndex = currentIndex,
                Chambers = chambers,
                AmmoSlots = revolverSlots,
            };
        }

        if (_recallFlammableQuery.TryComp(target, out var flammable))
        {
            snapshot.FlammableOnFire = flammable.OnFire;
            snapshot.FlammableFireStacks = flammable.FireStacks;
        }

        if (_recallGasTankQuery.TryComp(target, out var gasTank))
        {
            snapshot.GasTankAir = new GasMixture(gasTank.Air);
            snapshot.GasTankValveOpen = gasTank.ReleaseValveOpen;
            snapshot.GasTankReleasePressure = gasTank.ReleasePressure;
        }

        if (_recallWeldableQuery.TryComp(target, out var weldable))
            snapshot.Welded = weldable.IsWelded;

        if (_recallDoorQuery.TryComp(target, out var door))
            snapshot.DoorState = NormalizeDoorRecallState(door.State);

        if (_recallDoorBoltQuery.TryComp(target, out var doorBolt))
            snapshot.DoorBoltsDown = doorBolt.BoltsDown;

        if (_recallWiresPanelQuery.TryComp(target, out var wiresPanel))
            snapshot.WiresPanelOpen = wiresPanel.Open;

        if (_recallWiresQuery.TryComp(target, out var wires))
            snapshot.WireCutStates = _recallWires.CaptureRecallWireStates((target, wires));

        if (_recallBodyQuery.HasComp(target) || _recallMindContainerQuery.HasComp(target) || _recallHumanoidQuery.HasComp(target))
            snapshot.Body = CaptureBodySnapshot(target);
    }

    private static DoorState NormalizeDoorRecallState(DoorState state)
    {
        return state switch
        {
            DoorState.Opening or DoorState.Emagging => DoorState.Open,
            DoorState.Closing or DoorState.Denying => DoorState.Closed,
            _ => state,
        };
    }

    private void CaptureSolutions(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        if (!_recallSolutionManagerQuery.HasComp(target) && !_recallSolutionQuery.HasComp(target))
            return;

        var skipBlood = _recallBloodQuery.HasComp(target);
        foreach (var (name, soln) in _recallSolutions.EnumerateSolutions(target))
        {
            if (name == null)
                continue;

            if (skipBlood && name == BloodstreamComponent.DefaultBloodSolutionName)
                continue;

            (snapshot.Solutions ??= new()).Add((name, new Solution(soln.Comp.Solution)));
        }
    }

    private static TemporalStoreSnapshot CaptureStoreSnapshot(Entity<StoreComponent> store)
    {
        Dictionary<string, int>? purchases = null;
        foreach (var listing in store.Comp.FullListingsCatalog)
        {
            if (listing.PurchaseAmount > 0)
                (purchases ??= new())[listing.ID] = listing.PurchaseAmount;
        }

        return new TemporalStoreSnapshot
        {
            StoreUid = store.Owner,
            Balance = new Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2>(store.Comp.Balance),
            BalanceSpent = new Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2>(store.Comp.BalanceSpent),
            ListingPurchases = purchases,
        };
    }

    private TemporalBodySnapshot CaptureBodySnapshot(EntityUid target)
    {
        var bodySnapshot = new TemporalBodySnapshot();

        if (_recallMindContainerQuery.TryComp(target, out var mindContainer))
        {
            bodySnapshot.MindId = mindContainer.Mind;
            if (mindContainer.Mind is { } mindId)
            {
                // Сохраняем магазины (например, заблокированный на момент захвата аплинк КПК), привязанные к разуму игрока.
                var stores = AllEntityQuery<StoreComponent>();
                while (stores.MoveNext(out var storeUid, out var storeComp))
                {
                    if (storeComp.AccountOwner == mindId)
                        (bodySnapshot.OwnedStores ??= new()).Add(CaptureStoreSnapshot((storeUid, storeComp)));
                }
            }
        }

        if (_recallBodyQuery.TryComp(target, out var body) && body.Organs is { } organs)
        {
            var capturedOrgans = new List<(EntityUid Uid, EntProtoId? Prototype, ProtoId<OrganCategoryPrototype>? Category)>(organs.ContainedEntities.Count);
            foreach (var organUid in organs.ContainedEntities)
            {
                var proto = _recallMetaQuery.TryComp(organUid, out var organMeta) ? organMeta.EntityPrototype?.ID : null;
                var category = _recallOrganQuery.TryComp(organUid, out var organComp) ? organComp.Category : null;
                capturedOrgans.Add((organUid, proto, category));
            }

            bodySnapshot.Organs = capturedOrgans;
        }

        if (_recallImplantedQuery.TryComp(target, out var implanted))
        {
            foreach (var implantUid in implanted.ImplantContainer.ContainedEntities)
            {
                if (!_recallSubdermalImplantQuery.HasComp(implantUid) ||
                    !_recallMetaQuery.TryComp(implantUid, out var implantMeta) ||
                    implantMeta.EntityPrototype is not { } implantProto)
                    continue;

                var store = _recallStore.TryGetStore(implantUid, out var storeEnt)
                    ? CaptureStoreSnapshot(storeEnt.Value)
                    : null;
                (bodySnapshot.Implants ??= new()).Add(new TemporalImplantSnapshot(implantUid, implantProto.ID, store));
            }
        }

        if (_recallHumanoidQuery.TryComp(target, out var humanoid))
        {
            var humanoidSnapshot = new TemporalHumanoidSnapshot
            {
                Species = humanoid.Species,
                Sex = humanoid.Sex,
                Gender = humanoid.Gender,
                Age = humanoid.Age,
                Voice = humanoid.Voice,
            };

            if (_recallSunriseProfileQuery.TryComp(target, out var sunriseProfile))
            {
                humanoidSnapshot.TtsVoice = sunriseProfile.TtsVoice;
                humanoidSnapshot.BodyType = sunriseProfile.BodyType;
                humanoidSnapshot.Width = sunriseProfile.Width;
                humanoidSnapshot.Height = sunriseProfile.Height;
            }

            if (_recallSunriseLayersQuery.TryComp(target, out var baseLayers))
            {
                humanoidSnapshot.PermanentlyHiddenLayers = new HashSet<HumanoidVisualLayers>(baseLayers.PermanentlyHidden);
                humanoidSnapshot.CustomBaseLayers = SunriseHumanoidBodySystem.CloneCustomBaseLayers(baseLayers.CustomBaseLayers);
            }

            if (_recallVisualBodyQuery.HasComp(target) &&
                _recallVisualBody.TryGatherMarkingsData(target, null, out var organProfiles, out _, out var organMarkings))
            {
                humanoidSnapshot.OrganProfiles = new Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>(organProfiles);
                humanoidSnapshot.OrganMarkings = SunriseHumanoidBodySystem.CloneMarkings(organMarkings);
            }

            bodySnapshot.Humanoid = humanoidSnapshot;
        }

        return bodySnapshot;
    }

    private EntityUid? RespawnRecallTarget(TemporalAnomalySnapshot snapshot)
    {
        if (!snapshot.RespawnEligible ||
            snapshot.Prototype is not { } prototype ||
            !snapshot.Coordinates.IsValid(EntityManager) ||
            TerminatingOrDeleted(snapshot.Coordinates.EntityId))
            return null;

        var spawned = Spawn(prototype, snapshot.Coordinates);
        var transform = _pvsTransformQuery.Comp(spawned);
        _transform.SetLocalRotation(spawned, snapshot.LocalRotation, transform);
        if (!snapshot.CapturedInContainer)
        {
            _transform.AttachToGridOrMap(spawned, transform);
            if (snapshot.Anchored)
                _transform.AnchorEntity((spawned, transform));
        }

        if (_recallMetaQuery.TryComp(spawned, out var spawnedMeta))
        {
            if (snapshot.EntityName != null && spawnedMeta.EntityName != snapshot.EntityName)
                _recallMeta.SetEntityName(spawned, snapshot.EntityName, spawnedMeta, raiseEvents: false);
            if (snapshot.EntityDescription != null && spawnedMeta.EntityDescription != snapshot.EntityDescription)
                _recallMeta.SetEntityDescription(spawned, snapshot.EntityDescription, spawnedMeta);
        }

        if (snapshot.Body != null)
            RestoreRespawnedBody(spawned, snapshot.Body);

        return spawned;
    }

    private void RestoreExtendedState(EntityUid target, TemporalAnomalySnapshot snapshot, bool wasRespawned)
    {
        if (snapshot.StackCount is { } stackCount && _recallStackQuery.TryComp(target, out var stack))
        {
            if (stack.Count != stackCount)
                _recallStack.SetCount((target, stack), stackCount);
        }

        if (snapshot.BatteryCharge is { } batteryCharge && _recallBatteryQuery.TryComp(target, out var battery))
            _recallBattery.SetCharge((target, battery), batteryCharge);

        if (snapshot.Materials != null && _recallMaterialStorageQuery.TryComp(target, out var materialStorage))
            _recallMaterialStorage.RestoreLocalMaterials((target, materialStorage), snapshot.Materials);

        if (snapshot.Solutions != null)
            RestoreSolutions(target, snapshot.Solutions);

        if (snapshot.Store is { } storeSnapshot)
            RestoreStoreSnapshot(target, storeSnapshot, wasRespawned);

        if (snapshot.CartridgeSpent is { } spent && _recallCartridgeQuery.TryComp(target, out var cartridge))
            _recallGuns.RestoreCartridgeSpentState((target, cartridge), spent);

        if (snapshot.FlammableOnFire is { } savedOnFire && _recallFlammableQuery.TryComp(target, out var flammable))
        {
            var savedStacks = snapshot.FlammableFireStacks ?? 0f;
            if (!savedOnFire)
            {
                _recallFlammable.TryExtinguish((target, flammable));
                if (savedStacks != 0f)
                    _recallFlammable.SetFireStacks(target, savedStacks, flammable, ignite: false);
            }
            else
            {
                _recallFlammable.SetFireStacks(target, Math.Max(savedStacks, 0.1f), flammable, ignite: true);
            }
        }

        if (snapshot.GasTankAir is { } savedAir && _recallGasTankQuery.TryComp(target, out var gasTank))
        {
            gasTank.Air.CopyFrom(savedAir);
            gasTank.ReleaseValveOpen = snapshot.GasTankValveOpen ?? false;
            if (snapshot.GasTankReleasePressure is { } savedPressure)
                gasTank.ReleasePressure = savedPressure;
            Dirty(target, gasTank);
            _recallGasTanks.UpdateUserInterface((target, gasTank));
        }

        if (snapshot.WireCutStates != null && _recallWiresQuery.TryComp(target, out var wires))
            _recallWires.RestoreRecallWireStates((target, wires), snapshot.WireCutStates);

        if (snapshot.WiresPanelOpen is { } panelOpen &&
            _recallWiresPanelQuery.TryComp(target, out var panel) &&
            panel.Open != panelOpen)
        {
            _recallWires.TogglePanel(target, panel, panelOpen);
        }

        RestoreDoorAndWeldState(target, snapshot);

        if (!wasRespawned && snapshot.Body != null)
            RestoreLivingBody(target, snapshot.Body);
    }

    private void RestoreDoorAndWeldState(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        // Для EntityStorage сварка и открытие синхронизируются вместе с содержимым в RestoreRecallAttachments.
        if (snapshot.EntityStorageOpen != null)
            return;

        if (snapshot.DoorState is { } savedDoorState && _recallDoorQuery.TryComp(target, out var door))
        {
            if (_recallWeldableQuery.TryComp(target, out var weldable) && weldable.IsWelded)
                _recallWeldable.SetWeldedState(target, false, weldable);

            var hasBolt = _recallDoorBoltQuery.TryComp(target, out var doorBolt);
            if (hasBolt && snapshot.DoorBoltsDown == false)
                _recallDoors.SetBoltsDown((target, doorBolt!), false);

            if (savedDoorState != DoorState.Welded)
                _recallDoors.SetState(target, savedDoorState, door);

            if (hasBolt && snapshot.DoorBoltsDown == true)
                _recallDoors.SetBoltsDown((target, doorBolt!), true);

            if (weldable != null && snapshot.Welded == true)
                _recallWeldable.SetWeldedState(target, true, weldable);
            return;
        }

        if (snapshot.Welded is { } savedWelded && _recallWeldableQuery.TryComp(target, out var plainWeldable))
            _recallWeldable.SetWeldedState(target, savedWelded, plainWeldable);
    }

    private void RestoreSolutions(EntityUid target, List<(string Name, Solution Data)> savedSolutions)
    {
        foreach (var (name, saved) in savedSolutions)
        {
            if (!_recallSolutionManagerQuery.HasComp(target) && !_recallSolutionQuery.HasComp(target))
                return;

            if (!_recallSolutions.TryGetSolution(target, name, out var soln))
                continue;

            _recallSolutions.RemoveAllSolution(soln.Value);
            _recallSolutions.SetCapacity(soln.Value, saved.MaxVolume);
            _recallSolutions.TryAddSolution(soln.Value, new Solution(saved));
        }
    }

    private void RestoreStoreSnapshot(EntityUid target, TemporalStoreSnapshot snapshot, bool wasRespawned)
    {
        if (wasRespawned &&
            _recallRemoteStoreQuery.TryComp(target, out var remote) &&
            Exists(snapshot.StoreUid) &&
            !TerminatingOrDeleted(snapshot.StoreUid))
        {
            _recallStore.SetRemoteStore((target, remote), snapshot.StoreUid);
        }

        var storeUid = snapshot.StoreUid;
        if (!Exists(storeUid) || TerminatingOrDeleted(storeUid) || !_recallStoreQuery.TryComp(storeUid, out var storeComp))
        {
            if (!_recallStoreQuery.TryComp(target, out storeComp))
                return;
            storeUid = target;
        }

        storeComp.Balance.Clear();
        foreach (var (currency, amount) in snapshot.Balance)
            storeComp.Balance[currency] = amount;

        storeComp.BalanceSpent.Clear();
        foreach (var (currency, amount) in snapshot.BalanceSpent)
            storeComp.BalanceSpent[currency] = amount;

        foreach (var listing in storeComp.FullListingsCatalog)
        {
            listing.PurchaseAmount = snapshot.ListingPurchases != null &&
                                     snapshot.ListingPurchases.TryGetValue(listing.ID, out var count)
                ? count
                : 0;
        }

        _recallStore.UpdateUserInterface(null, storeUid, storeComp);
    }

    private void RestoreRespawnedBody(EntityUid target, TemporalBodySnapshot bodySnapshot)
    {
        if (bodySnapshot.Organs != null && _recallBodyQuery.TryComp(target, out var body) && body.Organs != null)
            ReconcileBodyOrgans((target, body), bodySnapshot.Organs, bodySnapshot, moveExisting: false);
        else
            TransferSavedMind(target, bodySnapshot);

        ApplyHumanoidSnapshot(target, bodySnapshot);
        ReconcileImplants(target, bodySnapshot.Implants, wasRespawned: true);

        if (bodySnapshot.OwnedStores != null)
        {
            foreach (var storeSnapshot in bodySnapshot.OwnedStores)
                RestoreStoreSnapshot(target, storeSnapshot, wasRespawned: false);
        }
    }

    private void RestoreLivingBody(EntityUid target, TemporalBodySnapshot bodySnapshot)
    {
        if (bodySnapshot.Organs != null && _recallBodyQuery.TryComp(target, out var body) && body.Organs != null)
            ReconcileBodyOrgans((target, body), bodySnapshot.Organs, bodySnapshot, moveExisting: true);
        else
            TransferSavedMind(target, bodySnapshot);

        ApplyHumanoidSnapshot(target, bodySnapshot);
        ReconcileImplants(target, bodySnapshot.Implants, wasRespawned: false);

        if (bodySnapshot.OwnedStores != null)
        {
            foreach (var storeSnapshot in bodySnapshot.OwnedStores)
                RestoreStoreSnapshot(target, storeSnapshot, wasRespawned: false);
        }
    }

    private void ApplyHumanoidSnapshot(EntityUid target, TemporalBodySnapshot bodySnapshot)
    {
        if (bodySnapshot.Humanoid is not { } humanoid)
            return;

        _recallSunriseBody.ApplyHumanoidProfileData(
            target,
            humanoid.Species,
            humanoid.Sex,
            humanoid.Gender,
            humanoid.Age,
            humanoid.Voice);

        if (humanoid.TtsVoice != null && humanoid.BodyType != null)
        {
            _recallSunriseProfile.ApplyProfileData(
                target,
                humanoid.TtsVoice.Value,
                humanoid.BodyType.Value,
                humanoid.Width,
                humanoid.Height);
        }

        if (humanoid.PermanentlyHiddenLayers != null && humanoid.CustomBaseLayers != null)
        {
            _recallSunriseBody.ApplyBaseLayersData(
                target,
                humanoid.PermanentlyHiddenLayers,
                humanoid.CustomBaseLayers);
        }

        if (humanoid.OrganProfiles != null)
            _recallVisualBody.ApplyProfiles(target, humanoid.OrganProfiles);

        if (humanoid.OrganMarkings != null)
            _recallVisualBody.ApplyMarkings(target, SunriseHumanoidBodySystem.CloneMarkings(humanoid.OrganMarkings));

        _recallIdentity.QueueIdentityUpdate(target);
    }

    private void ReconcileImplants(EntityUid target, List<TemporalImplantSnapshot>? savedImplants, bool wasRespawned)
    {
        if (!wasRespawned && _recallImplantedQuery.TryComp(target, out var existingImplanted))
        {
            _attachmentBuffer.Clear();
            foreach (var existing in existingImplanted.ImplantContainer.ContainedEntities)
            {
                var keep = false;
                if (savedImplants != null)
                {
                    for (var i = 0; i < savedImplants.Count; i++)
                    {
                        if (savedImplants[i].Uid == existing)
                        {
                            keep = true;
                            break;
                        }
                    }
                }

                if (!keep)
                    _attachmentBuffer.Add(existing);
            }

            foreach (var extra in _attachmentBuffer)
                _recallImplants.ForceRemove((target, existingImplanted), extra);
        }

        if (savedImplants == null)
            return;

        foreach (var implantSnapshot in savedImplants)
        {
            if (Exists(implantSnapshot.Uid) && !TerminatingOrDeleted(implantSnapshot.Uid))
            {
                if (!_recallImplantedQuery.TryComp(target, out var implanted) ||
                    !implanted.ImplantContainer.Contains(implantSnapshot.Uid))
                {
                    DetachForAttachment(implantSnapshot.Uid);
                    _recallImplants.ForceImplant(target, implantSnapshot.Uid);
                }

                if (implantSnapshot.Store is { } existingStore)
                    RestoreStoreSnapshot(implantSnapshot.Uid, existingStore, wasRespawned: false);
                continue;
            }

            var spawnedImplant = _recallImplants.AddImplant(target, implantSnapshot.Prototype);
            if (spawnedImplant != null && implantSnapshot.Store is { } storeSnapshot)
                RestoreStoreSnapshot(spawnedImplant.Value, storeSnapshot, wasRespawned: true);
        }
    }

    private void TransferSavedMind(EntityUid target, TemporalBodySnapshot bodySnapshot)
    {
        if (bodySnapshot.MindId is not { } mindId ||
            !Exists(mindId) ||
            TerminatingOrDeleted(mindId) ||
            !_recallMindQuery.TryComp(mindId, out var mind) ||
            mind.OwnedEntity == target ||
            !CanRestoreMindToBody(mind, bodySnapshot))
            return;

        _recallMind.TransferTo(mindId, target, ghostCheckOverride: true, mind: mind);
    }

    private bool CanRestoreMindToBody(MindComponent mind, TemporalBodySnapshot bodySnapshot)
    {
        if (mind.OwnedEntity is not { } owned || TerminatingOrDeleted(owned) ||
            _recallGhostQuery.HasComp(owned) || _recallOrganQuery.HasComp(owned))
            return true;

        if (bodySnapshot.Organs != null)
        {
            foreach (var (organUid, _, _) in bodySnapshot.Organs)
            {
                if (organUid == owned)
                    return true;
            }
        }

        return false;
    }

    private void ReconcileBodyOrgans(
        Entity<BodyComponent> body,
        List<(EntityUid Uid, EntProtoId? Prototype, ProtoId<OrganCategoryPrototype>? Category)> savedOrgans,
        TemporalBodySnapshot bodySnapshot,
        bool moveExisting)
    {
        if (body.Comp.Organs is not { } organContainer)
            return;

        // Для живого и пересозданного тела возвращаем уцелевшие органы (включая мозг с разумом игрока),
        // а уничтоженные заменяем свежими экземплярами сохранённых прототипов.
        if (moveExisting)
        {
            TransferSavedMind(body.Owner, bodySnapshot);

            foreach (var (organUid, organProto, _) in savedOrgans)
            {
                if (Exists(organUid) && !TerminatingOrDeleted(organUid))
                {
                    if (organContainer.Contains(organUid))
                        continue;

                    DetachForAttachment(organUid);
                    _recallContainers.Insert(organUid, organContainer, force: true);
                    continue;
                }

                if (organProto != null)
                {
                    var spawnedOrgan = Spawn(organProto.Value, new EntityCoordinates(body.Owner, default));
                    _recallContainers.Insert(spawnedOrgan, organContainer, force: true);
                }
            }

            return;
        }

        var existingOrgans = new List<EntityUid>(organContainer.ContainedEntities);
        var toInsertExisting = new List<EntityUid>();
        var missingProtos = new List<EntProtoId>();
        var extraExisting = new List<EntityUid>();

        foreach (var (organUid, organProto, _) in savedOrgans)
        {
            var matchIndex = FindMatchingOrganIndex(existingOrgans, organProto);
            if (Exists(organUid) && !TerminatingOrDeleted(organUid))
            {
                if (!organContainer.Contains(organUid))
                    toInsertExisting.Add(organUid);

                if (matchIndex >= 0)
                {
                    extraExisting.Add(existingOrgans[matchIndex]);
                    existingOrgans.RemoveAt(matchIndex);
                }

                continue;
            }

            if (matchIndex >= 0)
                existingOrgans.RemoveAt(matchIndex);
            else if (organProto != null)
                missingProtos.Add(organProto.Value);
        }

        extraExisting.AddRange(existingOrgans);

        foreach (var extra in extraExisting)
        {
            _recallContainers.Remove(extra, organContainer, force: true);
            QueueDel(extra);
        }

        // Переносим разум до вставки мозга, чтобы снять возможный визит призрака и не конфликтовать с BrainSystem.
        TransferSavedMind(body.Owner, bodySnapshot);

        foreach (var organUid in toInsertExisting)
        {
            DetachForAttachment(organUid);
            _recallContainers.Insert(organUid, organContainer, force: true);
        }

        foreach (var proto in missingProtos)
        {
            var spawnedOrgan = Spawn(proto, new EntityCoordinates(body.Owner, default));
            _recallContainers.Insert(spawnedOrgan, organContainer, force: true);
        }
    }

    private int FindMatchingOrganIndex(List<EntityUid> existingOrgans, EntProtoId? prototype)
    {
        if (prototype == null)
            return -1;

        for (var i = 0; i < existingOrgans.Count; i++)
        {
            var existingProto = _recallMetaQuery.TryComp(existingOrgans[i], out var existingMeta)
                ? existingMeta.EntityPrototype?.ID
                : null;
            if (existingProto == prototype)
                return i;
        }

        return -1;
    }

    private void RestoreRecallAttachments(
        TemporalAnomalyFieldComponent field,
        IReadOnlyList<EntityUid> targets,
        Dictionary<EntityUid, EntityUid> remap,
        HashSet<EntityUid> respawned)
    {
        foreach (var oldTarget in targets)
        {
            if (!field.RecallSnapshots.TryGetValue(oldTarget, out var snapshot))
                continue;

            var target = remap.GetValueOrDefault(oldTarget, oldTarget);
            if (!Exists(target) || TerminatingOrDeleted(target))
                continue;

            var wasRespawned = respawned.Contains(target);

            if (snapshot.InventorySlots != null && _recallInventoryQuery.TryComp(target, out var inventory))
            {
                foreach (var (slotName, oldItem) in snapshot.InventorySlots)
                {
                    var item = remap.GetValueOrDefault(oldItem, oldItem);
                    if (!Exists(item) || TerminatingOrDeleted(item))
                        continue;

                    if (_recallInventory.TryGetSlotEntity(target, slotName, out var currentItem, inventory))
                    {
                        if (currentItem == item)
                            continue;

                        _recallInventory.TryUnequip(target, slotName, out var displaced, silent: true, force: true, checkDoafter: false, inventory: inventory);
                        if (wasRespawned && displaced != null)
                            QueueDel(displaced.Value);
                    }

                    DetachForAttachment(item);
                    if (!_recallInventory.TryEquip(target, item, slotName, silent: true, force: true, inventory: inventory))
                        DropFallbackAtOwner(item, target);
                }
            }

            if (snapshot.HandItems != null && _recallHandsQuery.TryComp(target, out var hands))
            {
                foreach (var (handId, oldItem) in snapshot.HandItems)
                {
                    var item = remap.GetValueOrDefault(oldItem, oldItem);
                    if (!Exists(item) || TerminatingOrDeleted(item))
                        continue;

                    if (_recallHands.TryGetHeldItem((target, hands), handId, out var currentHeld))
                    {
                        if (currentHeld == item)
                            continue;

                        _recallHands.TryDrop((target, hands), handId, checkActionBlocker: false);
                        if (wasRespawned)
                            QueueDel(currentHeld.Value);
                    }

                    DetachForAttachment(item);
                    if (!_recallHands.TryPickup(target, item, handId, checkActionBlocker: false, animate: false, handsComp: hands))
                        DropFallbackAtOwner(item, target);
                }
            }

            if (snapshot.StorageItems != null && _recallStorageQuery.TryComp(target, out var storage))
            {
                if (wasRespawned)
                    _recallContainers.CleanContainer(storage.Container);

                foreach (var (oldItem, location) in snapshot.StorageItems)
                {
                    var item = remap.GetValueOrDefault(oldItem, oldItem);
                    if (!Exists(item) || TerminatingOrDeleted(item) || storage.StoredItems.ContainsKey(item))
                        continue;

                    DetachForAttachment(item);
                    if (!_recallStorage.InsertAt((target, storage), item, location, out _, playSound: false, stackAutomatically: false) &&
                        !_recallStorage.Insert(target, item, out _, storageComp: storage, playSound: false, stackAutomatically: false))
                    {
                        DropFallbackAtOwner(item, target);
                    }
                }
            }

            if (snapshot.ItemSlots != null && _recallItemSlotsQuery.TryComp(target, out var itemSlots))
            {
                foreach (var (slotId, oldItem) in snapshot.ItemSlots)
                {
                    var item = remap.GetValueOrDefault(oldItem, oldItem);
                    if (!Exists(item) || TerminatingOrDeleted(item))
                        continue;

                    DetachForAttachment(item);
                    if (!_recallItemSlots.TryRestoreRecallSlot((target, itemSlots), slotId, item, deleteDisplaced: wasRespawned))
                        DropFallbackAtOwner(item, target);
                }
            }

            if (snapshot.Ballistic is { } ballistic && _recallBallisticQuery.TryComp(target, out var ballisticComp))
            {
                _ballisticRestoreBuffer.Clear();
                foreach (var (ammoUid, ammoProto, spent) in ballistic.Entities)
                {
                    var ammo = remap.GetValueOrDefault(ammoUid, ammoUid);
                    if (!Exists(ammo) || TerminatingOrDeleted(ammo))
                    {
                        if (ammoProto == null)
                            continue;

                        ammo = Spawn(ammoProto.Value, _transform.GetMapCoordinates(target));
                    }
                    else
                    {
                        DetachForAttachment(ammo);
                    }

                    if (_recallCartridgeQuery.TryComp(ammo, out var cartridge))
                        _recallGuns.RestoreCartridgeSpentState((ammo, cartridge), spent);

                    _ballisticRestoreBuffer.Add(ammo);
                }

                _recallGuns.RestoreBallisticRecallState((target, ballisticComp), ballistic.UnspawnedCount, _ballisticRestoreBuffer);
                if (ballistic.BoltClosed != null && _recallChamberQuery.TryComp(target, out var chamber))
                    _recallGuns.RestoreBoltState((target, chamber), ballistic.BoltClosed);
            }

            if (snapshot.Revolver is { } revolver && _recallRevolverQuery.TryComp(target, out var revolverComp))
            {
                _revolverRestoreBuffer.Clear();
                foreach (var (slotUid, slotProto, spent) in revolver.AmmoSlots)
                {
                    if (slotUid is not { } oldSlotUid)
                    {
                        _revolverRestoreBuffer.Add(null);
                        continue;
                    }

                    var ammo = remap.GetValueOrDefault(oldSlotUid, oldSlotUid);
                    if (!Exists(ammo) || TerminatingOrDeleted(ammo))
                    {
                        if (slotProto == null)
                        {
                            _revolverRestoreBuffer.Add(null);
                            continue;
                        }

                        ammo = Spawn(slotProto.Value, _transform.GetMapCoordinates(target));
                    }
                    else
                    {
                        DetachForAttachment(ammo);
                    }

                    if (_recallCartridgeQuery.TryComp(ammo, out var cartridge))
                        _recallGuns.RestoreCartridgeSpentState((ammo, cartridge), spent);

                    _revolverRestoreBuffer.Add(ammo);
                }

                _recallGuns.RestoreRevolverRecallState(
                    (target, revolverComp),
                    revolver.CurrentIndex,
                    revolver.Chambers,
                    _revolverRestoreBuffer);
            }

            if (snapshot.EntityStorageOpen is { } storageOpen &&
                _recallEntityStorageQuery.TryComp(target, out var entityStorage))
            {
                if (_recallWeldableQuery.TryComp(target, out var storageWeldable) && storageWeldable.IsWelded)
                    _recallWeldable.SetWeldedState(target, false, storageWeldable);

                _attachmentBuffer.Clear();
                foreach (var currentItem in entityStorage.Contents.ContainedEntities)
                {
                    if (!ContainsMappedEntity(snapshot.EntityStorageItems, currentItem, remap))
                        _attachmentBuffer.Add(currentItem);
                }

                foreach (var unexpected in _attachmentBuffer)
                {
                    _recallEntityStorage.Remove(unexpected, target, entityStorage);
                    if (wasRespawned)
                        QueueDel(unexpected);
                }

                _recallEntityStorage.RestoreRecallOpenState((target, entityStorage), storageOpen);
                if (!storageOpen && snapshot.EntityStorageItems != null)
                {
                    foreach (var oldItem in snapshot.EntityStorageItems)
                    {
                        var item = remap.GetValueOrDefault(oldItem, oldItem);
                        if (!Exists(item) || TerminatingOrDeleted(item) || entityStorage.Contents.Contains(item))
                            continue;

                        DetachForAttachment(item);
                        if (!_recallEntityStorage.Insert(item, target, entityStorage))
                            DropFallbackAtOwner(item, target);
                    }

                    _recallEntityStorage.RestoreRecallOpenState((target, entityStorage), false);
                }

                if (_recallWeldableQuery.TryComp(target, out storageWeldable) && snapshot.Welded == true)
                    _recallWeldable.SetWeldedState(target, true, storageWeldable);
            }

            if (_recallCuffsQuery.TryComp(target, out var cuffable) &&
                (cuffable.Container.ContainedEntities.Count > 0 || snapshot.CuffItems != null))
            {
                _attachmentBuffer.Clear();
                foreach (var currentCuff in cuffable.Container.ContainedEntities)
                {
                    if (!ContainsMappedEntity(snapshot.CuffItems, currentCuff, remap))
                        _attachmentBuffer.Add(currentCuff);
                }

                foreach (var extraCuff in _attachmentBuffer)
                    _recallCuffs.Uncuff(target, null, extraCuff, cuffable);

                if (snapshot.CuffItems != null)
                {
                    foreach (var oldCuff in snapshot.CuffItems)
                    {
                        var cuff = remap.GetValueOrDefault(oldCuff, oldCuff);
                        if (!Exists(cuff) || TerminatingOrDeleted(cuff) || _recallCuffs.IsCuffedWith((target, cuffable), cuff))
                            continue;

                        DetachForAttachment(cuff);
                        DropFallbackAtOwner(cuff, target);
                        if (!_recallCuffs.TryRestoreRecallCuffs((target, cuffable), cuff))
                            DropFallbackAtOwner(cuff, target);
                    }
                }
            }

            if (snapshot.BuckledTo is { } oldStrap &&
                !snapshot.CapturedInContainer &&
                _recallBuckleQuery.TryComp(target, out var buckle) &&
                _recallMetaQuery.TryComp(target, out var targetMeta) &&
                (targetMeta.Flags & MetaDataFlags.InContainer) == 0)
            {
                var strap = remap.GetValueOrDefault(oldStrap, oldStrap);
                if (Exists(strap) && !TerminatingOrDeleted(strap))
                    _recallBuckle.TryBuckle(target, null, strap, buckle, popup: false);
            }
        }
    }

    private static bool ContainsMappedEntity(
        List<EntityUid>? savedItems,
        EntityUid currentItem,
        Dictionary<EntityUid, EntityUid> remap)
    {
        if (savedItems == null)
            return false;

        for (var i = 0; i < savedItems.Count; i++)
        {
            var mapped = remap.GetValueOrDefault(savedItems[i], savedItems[i]);
            if (mapped == currentItem)
                return true;
        }

        return false;
    }

    private void DetachForAttachment(EntityUid item)
    {
        if (_recallMetaQuery.TryComp(item, out var meta) &&
            (meta.Flags & MetaDataFlags.InContainer) != 0 &&
            _pvsTransformQuery.TryComp(item, out var transform))
            _recallContainers.TryRemoveFromContainer((item, transform, meta), force: true);

        if (_recallBuckleQuery.TryComp(item, out var buckle) && buckle.BuckledTo != null)
            _recallBuckle.Unbuckle((item, buckle), null);
        if (_recallPullableQuery.TryComp(item, out var pullable) && pullable.BeingPulled)
            _recallPulling.TryStopPull(item, pullable);
    }

    private void DropFallbackAtOwner(EntityUid item, EntityUid owner)
    {
        if (_pvsTransformQuery.TryComp(owner, out var ownerXform) &&
            ownerXform.MapID != MapId.Nullspace &&
            _pvsTransformQuery.TryComp(item, out var itemXform))
        {
            _transform.SetCoordinates(item, itemXform, ownerXform.Coordinates);
            _transform.AttachToGridOrMap(item, itemXform);
        }
    }
}
