using System.Diagnostics.CodeAnalysis;
using Content.Server.Access.Systems;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Выдаёт прибавки из <see cref="StationJobExtrasComponent"/> тем, кто появился на станции.
/// </summary>
public sealed partial class StationJobExtrasSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAccessSystem _access = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedJobSystem _job = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSystem _station = default!;

    private const string BackSlot = "back";

    public override void Initialize()
    {
        base.Initialize();

        // К этому времени обычное снаряжение уже надето, а доступ роли записан на карту.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);

        // На малом онлайне PresetIdCardSystem после высадки игроков записывает доступ на карты заново.
        SubscribeLocalEvent<RulePlayerJobsAssignedEvent>(OnJobsAssigned, after: [typeof(PresetIdCardSystem)]);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (!TryGetExtras(args.Station, args.JobId, out var extras))
            return;

        AddAccess(args.Mob, extras.Access);
        AddItems(args.Mob, extras.Items);
    }

    private void OnJobsAssigned(RulePlayerJobsAssignedEvent args)
    {
        foreach (var player in args.Players)
        {
            if (player.AttachedEntity is not { } mob || !_mind.TryGetMind(mob, out var mind, out _))
                continue;

            _job.MindTryGetJobId(mind, out var job);
            if (TryGetExtras(_station.GetOwningStation(mob), job, out var extras))
                AddAccess(mob, extras.Access);
        }
    }

    private bool TryGetExtras(
        EntityUid? station,
        ProtoId<JobPrototype>? job,
        [NotNullWhen(true)] out StationJobExtras? extras)
    {
        extras = null;
        return job is { } id &&
               TryComp<StationJobExtrasComponent>(station, out var comp) &&
               comp.Jobs.TryGetValue(id, out extras);
    }

    private void AddAccess(EntityUid mob, HashSet<ProtoId<AccessLevelPrototype>> access)
    {
        if (access.Count == 0 ||
            !_idCard.TryFindIdCard(mob, out var card) ||
            _access.TryGetTags(card) is not { } current)
        {
            return;
        }

        // Копия нужна: TrySetTags очищает тот самый набор, который вернул TryGetTags.
        var tags = new HashSet<ProtoId<AccessLevelPrototype>>(current);
        tags.UnionWith(access);
        _access.TrySetTags(card, tags);
    }

    private void AddItems(EntityUid mob, List<EntProtoId> items)
    {
        if (items.Count == 0)
            return;

        _inventory.TryGetSlotEntity(mob, BackSlot, out var back);
        TryComp<StorageComponent>(back, out var storage);
        var coordinates = _transform.GetMapCoordinates(mob);

        foreach (var prototype in items)
        {
            var item = Spawn(prototype, coordinates);

            if (back == null || storage == null ||
                !_storage.Insert(back.Value, item, out _, storageComp: storage, playSound: false))
            {
                _hands.PickupOrDrop(mob, item, checkActionBlocker: false, animate: false);
            }
        }
    }
}
