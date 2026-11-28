using System.Diagnostics;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.Doors.Components;
using Content.Server.Atmos.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Bible.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Decals;
using Content.Shared.Doors.Components;
using Content.Shared.Emp;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mindshield;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.WorldConversion;

public sealed partial class WorldConversionSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<SunriseMultiTileAirtightComponent> _multiTileQuery = default!;
    [Dependency] private EntityQuery<FixturesComponent> _fixturesQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<WallComponent> _wallQuery = default!;
    [Dependency] private EntityQuery<AirtightComponent> _airtightQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;
    [Dependency] private EntityQuery<TagComponent> _tagQuery = default!;
    [Dependency] private ChunkEntitySystem _chunkEntities = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private ClockworkBorgUpgradeSystem _borgUpgrade = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityQuery<DecalChunkComponent> _decalChunkQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<MindShieldComponent> _mindShieldQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<ClockworkBorgComponent> _clockBorgQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<StationAiCoreComponent> _aiCoreQuery = default!;
    [Dependency] private EntityQuery<ClockworkConvertedAiCoreComponent> _convertedAiCoreQuery = default!;
    [Dependency] private EntityQuery<RatvarJusticiarComponent> _ratvarQuery = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private EntityQuery<ClockworkAnimalComponent> _clockworkAnimalQuery = default!;
    [Dependency] private EntityQuery<GodmodeComponent> _godmodeQuery = default!;
    [Dependency] private EntityQuery<InventoryComponent> _inventoryQuery = default!;

    private readonly record struct ProtoConversionInfo(
        EntProtoId? TargetProto,
        bool IsWall,
        bool IsProtectedById,
        bool IsAlreadyConverted);

    private readonly List<EntityCoordinates> _multiTileBuffer = new();
    private readonly List<Vector2> _playerPosBuffer = new();
    private readonly HashSet<EntityUid> _targetGridsBuffer = new();
    private readonly Queue<(EntityUid GridUid, Vector2i Indices, Tile Tile, Tile OriginalTile)> _pendingWaveTilesQueue = new();
    private readonly Queue<EntityUid> _priorityEntitiesQueue = new();
    private readonly Queue<EntityUid> _pendingEntitiesQueue = new();
    private readonly Dictionary<string, ProtoConversionInfo> _protoInfoCache = new();
    private readonly Dictionary<int, Tile?> _tileTargetCache = new();
    private readonly HashSet<string> _mapConvertedTargetsCache = new();
    private readonly List<List<(EntityUid GridUid, Vector2i Indices, Tile Tile, Tile OriginalTile)>> _waveTileRings = new();
    private readonly List<List<EntityUid>> _waveEntityRings = new();
    private readonly HashSet<NetUserId> _waveHitSessions = new();
    private readonly HashSet<EntityUid> _waveAffectedMobs = new();
    private readonly Dictionary<EntityUid, List<(Vector2i GridIndices, Tile Tile)>> _waveRingTilesByGrid = new();
    private readonly List<EntityUid> _prepGrids = new();
    private readonly List<Box2> _prepTileBoxes = new();
    private readonly List<EntityUid> _prepEntityScanBuffer = new();
    private readonly HashSet<(EntityUid Grid, Vector2i Indices)> _conversionTileWrites = new();
    private readonly HashSet<Vector2i> _changedDecalTiles = new();
    private readonly HashSet<Vector2i> _touchedDecalChunks = new();
    private readonly List<ushort> _decalsToRemove = new();
    private readonly HashSet<ushort> _freeDecalIdSet = new();
    private readonly List<Vector2i> _neighborTileOffsetBuffer = new();
    private ProtoId<WorldConversionMapPrototype>? _protoResolveCacheMapId;
    private ProtoId<WorldConversionMapPrototype>? _activeBulkMapId;
    private bool _wavePreparing;
    private bool _waveActive;
    private bool _waveFastMode;
    private bool _waveAffectNonCultists;
    private bool _wavePreferTilesThisTick = true;
    private uint _activeWaveId;
    private MapId _waveMapId;
    private Vector2 _waveEpicenter;
    private ProtoId<WorldConversionMapPrototype>? _waveMapProtoId;
    private float _waveTargetDuration = DefaultWaveTargetDuration;
    private float _waveStepInterval = 0.16f;
    private float _waveStepTimer;
    private int _waveCurrentRing;
    private int _waveRingCount;
    private int _prepGridIndex;
    private bool _prepGridInitialized;
    private int _prepTileBoxIndex;
    private bool _prepGridTilesDone;
    private int _prepEntityScanIndex;
    private int _prepMaxRing = -1;
    private Matrix3x2 _prepGridMatrix;

    private const int MaxTilesPerTick = 180;
    private const int FastMaxTilesPerTick = 250;
    private const int MaxEntityCostPerTick = 12;
    private const int FastMaxEntityCostPerTick = 24;
    private const double PrepTickBudgetMs = 2.5;
    private const double UpdateTickBudgetMs = 6.0;
    private const int MaxEffectsPerAreaConversion = 64;
    private const float WaveRingStep = 2.5f;
    private const float DefaultWaveTargetDuration = 19.0f;
    private const float MinWaveStepInterval = 0.24f;
    private const float MaxWaveStepInterval = 0.40f;
    private const float PriorityPlayerRadius = 18f;
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<TagPrototype> DiagonalTag = "Diagonal";
    private static readonly EntProtoId PetrifyEffectProto = "SunriseClockworkGearConvertEffect";
    private static readonly EntProtoId MutedStatusEffectProto = "StatusEffectMuted";
    private static readonly SoundSpecifier WavePassSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/cult_spell.ogg", AudioParams.Default.WithVolume(-1f));
    private static readonly DamageSpecifier WaveResistDamage = new()
    {
        DamageDict =
        {
            ["Heat"] = 25,
            ["Shock"] = 20,
        }
    };

    private static readonly HashSet<string> AlreadyConvertedPrototypes =
    [
        "WallBrass",
        "WallClock",
        "WallClockReinforced",
        "WallClockFalse",
        "WindowClockwork",
        "SunriseWindowClockworkDirectional",
        "SunriseWindowClockworkDirectionalCorner",
        "RegalWindow",
        "ReinforcedRegalWindow",
        "SunriseWallGear",
        "TableBrass",
        "ChairBrass",
        "PinionAirlock",
        "PinionAirlockGlass",
        "SunriseMobClockworkMouse",
        "SunriseMobClockworkIan"
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WorldConversionOnUseComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<WorldConversionRequestedEvent>(OnWorldConversionRequested);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _protoInfoCache.Clear();
        _tileTargetCache.Clear();
        _mapConvertedTargetsCache.Clear();
        _protoResolveCacheMapId = null;
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (_conversionTileWrites.Count == 0)
            return;

        _changedDecalTiles.Clear();
        _touchedDecalChunks.Clear();

        foreach (var change in args.Changes)
        {
            if (change.NewTile.IsEmpty || !_conversionTileWrites.Contains((args.Entity, change.GridIndices)))
                continue;

            _changedDecalTiles.Add(change.GridIndices);
            _touchedDecalChunks.Add(ChunkEntitySystem.GetChunkIndices(new Vector2(change.GridIndices.X, change.GridIndices.Y)));
        }

        if (_changedDecalTiles.Count == 0)
            return;

        foreach (var chunkIdx in _touchedDecalChunks)
        {
            if (!_chunkEntities.TryGetChunk(args.Entity, chunkIdx, out var chunkEnt) ||
                !_decalChunkQuery.TryComp(chunkEnt.Value.Owner, out var decalChunk) ||
                decalChunk.Decals.Count == 0)
            {
                continue;
            }

            _decalsToRemove.Clear();
            foreach (var (id, decal) in decalChunk.Decals)
            {
                var tilePos = new Vector2i((int)MathF.Floor(decal.Coordinates.X), (int)MathF.Floor(decal.Coordinates.Y));
                if (_changedDecalTiles.Contains(tilePos))
                    _decalsToRemove.Add(id);
            }

            if (_decalsToRemove.Count == 0)
                continue;

            foreach (var id in _decalsToRemove)
                decalChunk.Decals.Remove(id);

            if (decalChunk.Decals.Count == 0)
            {
                RemComp(chunkEnt.Value.Owner, decalChunk);
                _chunkEntities.TryRemoveChunk((chunkEnt.Value.Owner, chunkEnt.Value.Comp, MetaData(chunkEnt.Value.Owner)));
                continue;
            }

            _freeDecalIdSet.Clear();
            foreach (var freeId in decalChunk.FreeDecalIds)
                _freeDecalIdSet.Add(freeId);

            var addedFreeId = false;
            foreach (var id in _decalsToRemove)
            {
                if (id <= DecalChunkComponent.MaxServerDecalId && _freeDecalIdSet.Add(id))
                {
                    decalChunk.FreeDecalIds.Add(id);
                    addedFreeId = true;
                }
            }

            if (addedFreeId)
                decalChunk.FreeDecalIds.Sort((a, b) => b.CompareTo(a));

            DirtyField(chunkEnt.Value.Owner, decalChunk, nameof(DecalChunkComponent.Decals));
        }
    }

    /// <summary>
    /// Универсально конвертирует один тайл пола: сначала проверяет тайл прямо под <paramref name="center"/>,
    /// иначе выбирает случайный подходящий тайл в пределах <paramref name="radius"/> и спавнит <see cref="WorldConversionMapPrototype.FloorConvertEffect"/>.
    /// </summary>
    public bool TryConvertNeighborFloor(
        EntityCoordinates center,
        ProtoId<WorldConversionMapPrototype> mapId,
        int radius = 5,
        bool playEffect = true,
        ProtoId<ContentTileDefinition>? targetTileOverride = null)
    {
        if (!_proto.TryIndex(mapId, out var mapProto))
            return false;

        var targetTileId = targetTileOverride ?? mapProto.DefaultFloorTile;
        if (targetTileId == null || !_tileDef.TryGetDefinition(targetTileId.Value, out var targetDef))
            return false;

        if (_transform.GetGrid(center) is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        var centerTile = _maps.CoordinatesToTile(gridUid, grid, center);
        var centerTileRef = _maps.GetTileRef(gridUid, grid, centerTile);
        if (!centerTileRef.Tile.IsEmpty && centerTileRef.Tile.TypeId != targetDef.TileId)
        {
            SetConvertedTile(gridUid, grid, centerTile, new Tile(targetDef.TileId), mapProto.ClearDecalsOnFloorConvert);
            if (playEffect && mapProto.FloorConvertEffect is { } centerEffect)
                Spawn(centerEffect, _maps.GridTileToLocal(gridUid, grid, centerTile));
            return true;
        }

        if (radius <= 0)
            return false;

        _neighborTileOffsetBuffer.Clear();
        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                _neighborTileOffsetBuffer.Add(new Vector2i(dx, dy));
            }
        }

        _random.Shuffle(_neighborTileOffsetBuffer);

        foreach (var offset in _neighborTileOffsetBuffer)
        {
            var indices = centerTile + offset;
            var tileRef = _maps.GetTileRef(gridUid, grid, indices);
            if (tileRef.Tile.IsEmpty || tileRef.Tile.TypeId == targetDef.TileId)
                continue;

            SetConvertedTile(gridUid, grid, indices, new Tile(targetDef.TileId), mapProto.ClearDecalsOnFloorConvert);
            if (playEffect && mapProto.FloorConvertEffect is { } effectProto)
                Spawn(effectProto, _maps.GridTileToLocal(gridUid, grid, indices));
            return true;
        }

        return false;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        ClearPendingConversions();
    }

    /// <summary>
    /// Очищает очередь поэтапной и волновой конверсии станции.
    /// </summary>
    public bool HasPendingConversions => _wavePreparing || _waveActive ||
        _pendingWaveTilesQueue.Count > 0 || _priorityEntitiesQueue.Count > 0 || _pendingEntitiesQueue.Count > 0;

    public void ClearPendingConversions()
    {
        _conversionTileWrites.Clear();
        _pendingWaveTilesQueue.Clear();
        _priorityEntitiesQueue.Clear();
        _pendingEntitiesQueue.Clear();
        _prepGrids.Clear();
        _prepTileBoxes.Clear();
        _prepEntityScanBuffer.Clear();
        _activeBulkMapId = null;

        if (_activeWaveId != 0)
        {
            _expandingWave.StopWave(_activeWaveId);
            _activeWaveId = 0;
        }

        _wavePreparing = false;
        _waveActive = false;
        _waveFastMode = false;
        _waveAffectNonCultists = false;
        _wavePreferTilesThisTick = true;
        _waveMapId = MapId.Nullspace;
        _waveMapProtoId = null;
        _waveTargetDuration = DefaultWaveTargetDuration;
        _waveStepTimer = 0f;
        _waveCurrentRing = 0;
        _waveRingCount = 0;
        _prepGridIndex = 0;
        _prepGridInitialized = false;
        _prepTileBoxIndex = 0;
        _prepGridTilesDone = false;
        _prepEntityScanIndex = 0;
        _prepMaxRing = -1;
        _waveHitSessions.Clear();
        _waveAffectedMobs.Clear();
        _waveRingTilesByGrid.Clear();
        foreach (var ring in _waveTileRings)
            ring.Clear();
        foreach (var ring in _waveEntityRings)
            ring.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_wavePreparing && _waveMapProtoId != null)
        {
            if (!_proto.TryIndex(_waveMapProtoId.Value, out var prepProto))
            {
                ClearPendingConversions();
                return;
            }

            StepWavePreparation(prepProto, unlimited: false);
            return;
        }

        if (!_waveActive &&
            _pendingWaveTilesQueue.Count == 0 &&
            _priorityEntitiesQueue.Count == 0 &&
            _pendingEntitiesQueue.Count == 0)
        {
            return;
        }

        if (_waveActive && _waveMapProtoId != null)
        {
            if (!_proto.TryIndex(_waveMapProtoId.Value, out var waveProto))
            {
                ClearPendingConversions();
                return;
            }

            _waveStepTimer += frameTime;
            if (_waveCurrentRing < _waveRingCount && _waveStepTimer >= _waveStepInterval)
            {
                _waveStepTimer = MathF.Min(_waveStepTimer - _waveStepInterval, _waveStepInterval);
                ProcessWaveRing(_waveCurrentRing, waveProto);
                _waveCurrentRing++;
            }

            if (_waveCurrentRing >= _waveRingCount)
                _waveActive = false;
        }

        var hasTiles = _pendingWaveTilesQueue.Count > 0;
        var hasEntities = (_priorityEntitiesQueue.Count > 0 || _pendingEntitiesQueue.Count > 0) && _activeBulkMapId != null;
        var runTiles = hasTiles && (_waveFastMode || _wavePreferTilesThisTick || !hasEntities);
        var runEntities = hasEntities && (_waveFastMode || !runTiles);

        if (runTiles)
        {
            var tileBudget = _waveFastMode ? FastMaxTilesPerTick : MaxTilesPerTick;
            var tickTiles = 0;

            foreach (var list in _waveRingTilesByGrid.Values)
                list.Clear();

            while (tickTiles < tileBudget && _pendingWaveTilesQueue.TryDequeue(out var tileEntry))
            {
                tickTiles++;
                if (!_gridQuery.TryComp(tileEntry.GridUid, out var currentGrid) ||
                    TerminatingOrDeleted(tileEntry.GridUid) || EntityManager.IsQueuedForDeletion(tileEntry.GridUid) ||
                    _maps.GetTileRef(tileEntry.GridUid, currentGrid, tileEntry.Indices).Tile != tileEntry.OriginalTile)
                    continue;

                if (!_waveRingTilesByGrid.TryGetValue(tileEntry.GridUid, out var list))
                {
                    list = new List<(Vector2i, Tile)>();
                    _waveRingTilesByGrid[tileEntry.GridUid] = list;
                }

                list.Add((tileEntry.Indices, tileEntry.Tile));

            }

            foreach (var (gridUid, list) in _waveRingTilesByGrid)
            {
                if (list.Count > 0 && _gridQuery.TryGetComponent(gridUid, out var grid))
                {
                    var clearDecals = _waveMapProtoId is { } mapId &&
                        _proto.Index(mapId).ClearDecalsOnFloorConvert;
                    if (clearDecals)
                    {
                        foreach (var (indices, _) in list)
                            _conversionTileWrites.Add((gridUid, indices));
                    }

                    try
                    {
                        _maps.SetTiles(gridUid, grid, list);
                    }
                    finally
                    {
                        _conversionTileWrites.Clear();
                    }
                }
            }

            if (!_waveFastMode)
                _wavePreferTilesThisTick = false;
        }

        if (runEntities && _activeBulkMapId != null)
        {
            if (!_proto.TryIndex(_activeBulkMapId.Value, out var mapProto))
            {
                ClearPendingConversions();
                return;
            }

            var startTimestamp = Stopwatch.GetTimestamp();
            var costBudget = _waveFastMode ? FastMaxEntityCostPerTick : MaxEntityCostPerTick;
            var spentCost = 0;

            while (spentCost < costBudget &&
                   (_waveFastMode || Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds < UpdateTickBudgetMs) &&
                   TryDequeueConversionEntity(out var ent))
            {
                if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                    continue;

                var cost = GetEntityConversionCost(ent);
                var spawnMobEffect = _waveAffectNonCultists && _mobStateQuery.HasComponent(ent);
                TryConvertEntityForced(ent, mapProto, playEffect: spawnMobEffect);
                spentCost += cost;
            }

            if (!_waveFastMode)
                _wavePreferTilesThisTick = true;
        }

        if (!_waveActive &&
            _pendingWaveTilesQueue.Count == 0 &&
            _priorityEntitiesQueue.Count == 0 &&
            _pendingEntitiesQueue.Count == 0 &&
            _activeBulkMapId != null)
        {
            ClearPendingConversions();
        }
    }

    private int GetEntityConversionCost(EntityUid ent)
    {
        if (_doorQuery.HasComponent(ent))
            return 3;

        if (_wallQuery.HasComponent(ent) || _airtightQuery.HasComponent(ent))
            return 2;

        return 1;
    }

    private bool TryDequeueConversionEntity(out EntityUid ent)
    {
        if (_priorityEntitiesQueue.TryDequeue(out ent))
            return true;

        return _pendingEntitiesQueue.TryDequeue(out ent);
    }

    /// <summary>
    /// Запускает расширяющуюся круговую волну конвертации станции от заданного эпицентра (обычно от позиции Ратвара):
    /// подготовка раскладывается на тики без стартового фриза, а полы и сущности обрабатываются порционно в <see cref="Update"/>.
    /// </summary>
    public void StartStationConversionWave(
        MapId mapId,
        Vector2 epicenterWorldPos,
        ProtoId<WorldConversionMapPrototype> mapIdProto,
        float targetDurationSeconds = DefaultWaveTargetDuration,
        bool affectNonCultists = false)
    {
        if (!_proto.TryIndex(mapIdProto, out var mapProto))
            return;

        ClearPendingConversions();
        EnsureCacheForMap(mapProto);
        _targetGridsBuffer.Clear();

        var stationQuery = EntityQueryEnumerator<StationDataComponent>();
        while (stationQuery.MoveNext(out _, out var stationData))
        {
            foreach (var gridUid in stationData.Grids)
            {
                if (_xformQuery.TryGetComponent(gridUid, out var gridXform) && gridXform.MapID == mapId)
                    _targetGridsBuffer.Add(gridUid);
            }
        }

        if (_targetGridsBuffer.Count == 0)
        {
            var gridQuery = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out var gridUid, out _, out var gridXform))
            {
                if (gridXform.MapID == mapId)
                    _targetGridsBuffer.Add(gridUid);
            }
        }

        if (_targetGridsBuffer.Count == 0)
            return;

        _prepGrids.Clear();
        foreach (var gridUid in _targetGridsBuffer)
            _prepGrids.Add(gridUid);

        _waveMapId = mapId;
        _waveEpicenter = epicenterWorldPos;
        _waveMapProtoId = mapIdProto;
        _activeBulkMapId = mapIdProto;
        _waveTargetDuration = targetDurationSeconds;
        _waveFastMode = targetDurationSeconds < 0.5f;
        _waveAffectNonCultists = affectNonCultists;
        _wavePreparing = true;
        _prepGridIndex = 0;
        _prepGridInitialized = false;
        _prepTileBoxes.Clear();
        _prepTileBoxIndex = 0;
        _prepGridTilesDone = false;
        _prepEntityScanBuffer.Clear();
        _prepEntityScanIndex = 0;
        _prepMaxRing = -1;

        StepWavePreparation(mapProto, unlimited: _waveFastMode);
    }

    private void StepWavePreparation(WorldConversionMapPrototype mapProto, bool unlimited)
    {
        var startTimestamp = Stopwatch.GetTimestamp();

        while (_prepGridIndex < _prepGrids.Count)
        {
            var gridUid = _prepGrids[_prepGridIndex];
            if (!_gridQuery.TryGetComponent(gridUid, out var grid) || !_xformQuery.TryGetComponent(gridUid, out var gridXform))
            {
                _prepGridIndex++;
                _prepGridInitialized = false;
                _prepTileBoxes.Clear();
                _prepTileBoxIndex = 0;
                _prepGridTilesDone = false;
                _prepEntityScanBuffer.Clear();
                _prepEntityScanIndex = 0;
                continue;
            }

            _prepGridMatrix = _transform.GetWorldMatrix(gridXform, _xformQuery);

            if (!_prepGridInitialized)
            {
                _prepTileBoxes.Clear();
                _prepTileBoxIndex = 0;
                var localAabb = grid.LocalAABB;
                var tileSize = (float)grid.TileSize;
                if (!localAabb.IsEmpty() && tileSize > 0f)
                {
                    const int blockTiles = 16;
                    var minTx = (int)MathF.Floor(localAabb.Left / tileSize);
                    var maxTx = (int)MathF.Ceiling(localAabb.Right / tileSize) - 1;
                    var minTy = (int)MathF.Floor(localAabb.Bottom / tileSize);
                    var maxTy = (int)MathF.Ceiling(localAabb.Top / tileSize) - 1;

                    for (var tx0 = minTx; tx0 <= maxTx; tx0 += blockTiles)
                    {
                        var tx1 = Math.Min(tx0 + blockTiles, maxTx + 1);
                        for (var ty0 = minTy; ty0 <= maxTy; ty0 += blockTiles)
                        {
                            var ty1 = Math.Min(ty0 + blockTiles, maxTy + 1);
                            _prepTileBoxes.Add(new Box2(
                                (tx0 + 0.05f) * tileSize,
                                (ty0 + 0.05f) * tileSize,
                                (tx1 - 0.05f) * tileSize,
                                (ty1 - 0.05f) * tileSize));
                        }
                    }
                }

                _prepGridTilesDone = _prepTileBoxes.Count == 0;
                _prepGridInitialized = true;
            }

            if (!_prepGridTilesDone)
            {
                var tileSize = (float)grid.TileSize;
                var halfTile = tileSize * 0.5f;

                while (_prepTileBoxIndex < _prepTileBoxes.Count)
                {
                    var box = _prepTileBoxes[_prepTileBoxIndex++];
                    var tiles = _maps.GetLocalTilesIntersecting(gridUid, grid, box);
                    foreach (var tileRef in tiles)
                    {
                        if (tileRef.Tile.IsEmpty)
                            continue;

                        var targetTile = ResolveTileTarget(tileRef.Tile.TypeId, mapProto);
                        if (targetTile == null)
                            continue;

                        var localCenter = new Vector2(tileRef.GridIndices.X * tileSize + halfTile, tileRef.GridIndices.Y * tileSize + halfTile);
                        var worldPos = Vector2.Transform(localCenter, _prepGridMatrix);
                        var ring = (int)(Vector2.Distance(worldPos, _waveEpicenter) / WaveRingStep);
                        EnsureWaveRingCapacity(ring);
                        _waveTileRings[ring].Add((gridUid, tileRef.GridIndices, targetTile.Value, tileRef.Tile));
                        if (ring > _prepMaxRing)
                            _prepMaxRing = ring;
                    }

                    if (!unlimited && Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds >= PrepTickBudgetMs)
                        return;
                }

                _prepGridTilesDone = true;
                _prepTileBoxes.Clear();
                _prepEntityScanBuffer.Clear();
                _prepEntityScanIndex = 0;

                var childEnum = gridXform.ChildEnumerator;
                while (childEnum.MoveNext(out var child))
                    _prepEntityScanBuffer.Add(child);

                if (!unlimited && Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds >= PrepTickBudgetMs)
                    return;
            }

            while (_prepEntityScanIndex < _prepEntityScanBuffer.Count)
            {
                var child = _prepEntityScanBuffer[_prepEntityScanIndex++];
                if (TerminatingOrDeleted(child) || EntityManager.IsQueuedForDeletion(child))
                    continue;

                if (!TryGetConversionCandidate(child, mapProto, out _))
                    continue;

                if (!_xformQuery.TryGetComponent(child, out var childXform))
                    continue;

                var worldPos = childXform.ParentUid == gridUid
                    ? Vector2.Transform(childXform.LocalPosition, _prepGridMatrix)
                    : _transform.GetWorldPosition(childXform, _xformQuery);
                var ring = (int)(Vector2.Distance(worldPos, _waveEpicenter) / WaveRingStep);
                EnsureWaveRingCapacity(ring);
                _waveEntityRings[ring].Add(child);
                if (ring > _prepMaxRing)
                    _prepMaxRing = ring;

                if (!unlimited && (_prepEntityScanIndex & 63) == 0 && Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds >= PrepTickBudgetMs)
                    return;
            }

            _prepGridIndex++;
            _prepGridInitialized = false;
            _prepTileBoxes.Clear();
            _prepTileBoxIndex = 0;
            _prepGridTilesDone = false;
            _prepEntityScanBuffer.Clear();
            _prepEntityScanIndex = 0;
        }

        FinalizeWavePreparation();
    }

    private void FinalizeWavePreparation()
    {
        _wavePreparing = false;
        _prepGrids.Clear();
        _prepTileBoxes.Clear();
        _prepEntityScanBuffer.Clear();

        if (_prepMaxRing < 0)
        {
            ClearPendingConversions();
            return;
        }

        _waveActive = true;
        _waveRingCount = _prepMaxRing + 1;
        _waveCurrentRing = 0;
        _wavePreferTilesThisTick = true;

        var minInterval = _waveFastMode ? 0.01f : MinWaveStepInterval;
        _waveStepInterval = Math.Clamp(_waveTargetDuration / Math.Max(1, _waveRingCount), minInterval, MaxWaveStepInterval);
        _waveStepTimer = _waveStepInterval; // Запускаем 0-е кольцо на первом же тике после подготовки.

        if (!_waveFastMode)
        {
            var maxRadius = _waveRingCount * WaveRingStep + 1.0f;
            var waveSpeed = WaveRingStep / _waveStepInterval;
            _activeWaveId = _expandingWave.SpawnConversionWave(_waveMapId, _waveEpicenter, WaveRingStep + 0.75f, maxRadius, waveSpeed);
        }
    }

    private void SetConvertedTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices, Tile tile, bool clearDecals)
    {
        if (clearDecals)
            _conversionTileWrites.Add((gridUid, indices));
        try
        {
            _maps.SetTile(gridUid, grid, indices, tile);
        }
        finally
        {
            if (clearDecals)
                _conversionTileWrites.Remove((gridUid, indices));
        }
    }

    private Tile? ResolveTileTarget(int typeId, WorldConversionMapPrototype mapProto)
    {
        if (_tileTargetCache.TryGetValue(typeId, out var cached))
            return cached;

        Tile? targetTile = null;
        var currentDef = (ContentTileDefinition)_tileDef[typeId];
        if (mapProto.TileConversions.TryGetValue(currentDef.ID, out var targetTileId))
        {
            var targetDef = (ContentTileDefinition)_tileDef[targetTileId];
            if (targetDef.TileId != typeId)
                targetTile = new Tile(targetDef.TileId);
        }
        else if (mapProto.DefaultFloorTile != null && currentDef.ID != mapProto.DefaultFloorTile.Value)
        {
            var defaultDef = (ContentTileDefinition)_tileDef[mapProto.DefaultFloorTile.Value];
            if (defaultDef.TileId != typeId)
                targetTile = new Tile(defaultDef.TileId);
        }

        _tileTargetCache[typeId] = targetTile;
        return targetTile;
    }

    private void EnsureWaveRingCapacity(int ringIndex)
    {
        while (_waveTileRings.Count <= ringIndex)
        {
            _waveTileRings.Add(new List<(EntityUid, Vector2i, Tile, Tile)>());
            _waveEntityRings.Add(new List<EntityUid>());
        }
    }

    private void ProcessWaveRing(int ringIndex, WorldConversionMapPrototype mapProto)
    {
        _playerPosBuffer.Clear();
        var waveFrontRadiusSq = ((ringIndex + 1) * WaveRingStep) * ((ringIndex + 1) * WaveRingStep);

        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out var playerUid, out var actor, out var actorXform))
        {
            if (actorXform.MapID != _waveMapId)
                continue;

            var playerPos = _transform.GetWorldPosition(actorXform, _xformQuery);
            _playerPosBuffer.Add(playerPos);

            var userId = actor.PlayerSession.UserId;
            if (!_waveHitSessions.Contains(userId) && (playerPos - _waveEpicenter).LengthSquared() <= waveFrontRadiusSq)
            {
                _waveHitSessions.Add(userId);
                _audio.PlayGlobal(WavePassSound, Filter.SinglePlayer(actor.PlayerSession), false);
                RaiseNetworkEvent(new ClockworkShaderImpulseEvent(1.0f, 0.30f), actor.PlayerSession);
                RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.42f, 0.9f), actor.PlayerSession);
            }
        }

        if (_waveAffectNonCultists)
            ApplyWaveEffectToNonCultists(waveFrontRadiusSq);

        var tileRing = _waveTileRings[ringIndex];
        if (tileRing.Count > 0)
        {
            foreach (var tileEntry in tileRing)
                _pendingWaveTilesQueue.Enqueue(tileEntry);

            tileRing.Clear();
        }

        var entityRing = _waveEntityRings[ringIndex];
        if (entityRing.Count > 0)
        {
            var priorityRadiusSq = PriorityPlayerRadius * PriorityPlayerRadius;
            foreach (var ent in entityRing)
            {
                var isPriority = false;
                if (_playerPosBuffer.Count > 0 && _xformQuery.TryGetComponent(ent, out var entXform))
                {
                    var entPos = _transform.GetWorldPosition(entXform, _xformQuery);
                    foreach (var pPos in _playerPosBuffer)
                    {
                        if ((entPos - pPos).LengthSquared() <= priorityRadiusSq)
                        {
                            isPriority = true;
                            break;
                        }
                    }
                }

                if (isPriority)
                    _priorityEntitiesQueue.Enqueue(ent);
                else
                    _pendingEntitiesQueue.Enqueue(ent);
            }

            entityRing.Clear();
        }
    }

    private void ApplyWaveEffectToNonCultists(float waveFrontRadiusSq)
    {
        var mobQuery = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobQuery.MoveNext(out var mobUid, out var mobState, out var mobXform))
        {
            if (mobXform.MapID != _waveMapId ||
                _waveAffectedMobs.Contains(mobUid) ||
                TerminatingOrDeleted(mobUid) ||
                EntityManager.IsQueuedForDeletion(mobUid) ||
                _ghostQuery.HasComponent(mobUid) ||
                _cultistQuery.HasComponent(mobUid) ||
                _clockworkAnimalQuery.HasComponent(mobUid) ||
                _clockBorgQuery.HasComponent(mobUid) ||
                _scarabQuery.HasComponent(mobUid) ||
                _ratvarQuery.HasComponent(mobUid) ||
                _godmodeQuery.HasComponent(mobUid))
            {
                continue;
            }

            if (!_mobState.IsAlive(mobUid, mobState))
                continue;

            var mobWorldPos = _transform.GetWorldPosition(mobXform, _xformQuery);
            if ((mobWorldPos - _waveEpicenter).LengthSquared() > waveFrontRadiusSq)
                continue;

            _waveAffectedMobs.Add(mobUid);

            if (_borgQuery.TryGetComponent(mobUid, out var borg))
            {
                if (_borgUpgrade.TryConvertBorgFull((mobUid, borg)))
                {
                    _popup.PopupEntity(Loc.GetString("clockwork-wave-borg-converted"), mobUid, mobUid, PopupType.LargeCaution);
                }
                else
                {
                    _emp.TryEmpEffects(mobUid, 50000f, TimeSpan.FromSeconds(15));
                    var borgPetrified = EnsureComp<ClockworkBrassPetrifiedComponent>(mobUid);
                    Dirty(mobUid, borgPetrified);
                    Spawn(PetrifyEffectProto, _transform.GetMapCoordinates(mobUid, mobXform));
                }

                continue;
            }

            if (!_humanoidQuery.HasComponent(mobUid))
                continue;

            _mindShield.GetMindshieldStatus(mobUid, out var isMindshielded, out _);
            var resisted = isMindshielded || _mindShieldQuery.HasComponent(mobUid) || _bibleUserQuery.HasComponent(mobUid);

            if (resisted)
            {
                _stun.TryKnockdown(mobUid, TimeSpan.FromSeconds(4), force: true);
                _damageable.TryChangeDamage(mobUid, WaveResistDamage, true);
                _popup.PopupEntity(Loc.GetString("clockwork-wave-petrify-resisted"), mobUid, mobUid, PopupType.LargeCaution);
            }
            else
            {
                var petrified = EnsureComp<ClockworkBrassPetrifiedComponent>(mobUid);
                Dirty(mobUid, petrified);
                Spawn(PetrifyEffectProto, _transform.GetMapCoordinates(mobUid, mobXform));
                _stun.TryAddStunDuration(mobUid, TimeSpan.FromSeconds(30));
                _statusEffects.TryAddStatusEffectDuration(mobUid, MutedStatusEffectProto, TimeSpan.FromSeconds(30));
                _popup.PopupEntity(Loc.GetString("clockwork-wave-petrified-popup"), mobUid, mobUid, PopupType.LargeCaution);
            }
        }

        var aiQuery = EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
        while (aiQuery.MoveNext(out var aiCoreUid, out var aiCore, out var aiXform))
        {
            if (aiXform.MapID != _waveMapId ||
                _waveAffectedMobs.Contains(aiCoreUid) ||
                TerminatingOrDeleted(aiCoreUid) ||
                EntityManager.IsQueuedForDeletion(aiCoreUid) ||
                _convertedAiCoreQuery.HasComponent(aiCoreUid) ||
                _godmodeQuery.HasComponent(aiCoreUid))
            {
                continue;
            }

            var aiWorldPos = _transform.GetWorldPosition(aiXform, _xformQuery);
            if ((aiWorldPos - _waveEpicenter).LengthSquared() > waveFrontRadiusSq)
                continue;

            _waveAffectedMobs.Add(aiCoreUid);

            if (_borgUpgrade.TryConvertStationAiToClockwork((aiCoreUid, aiCore)))
                Spawn(PetrifyEffectProto, _transform.GetMapCoordinates(aiCoreUid, aiXform));
        }
    }

    /// <summary>
    /// Запускает конверсию всей станции без крашей и фризов: делегирует в круговую волну от центра грида.
    /// </summary>
    public void StartStationConversion(
        MapId mapId,
        ProtoId<WorldConversionMapPrototype> mapIdProto)
    {
        var epicenter = Vector2.Zero;
        var found = false;

        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out _, out _, out var actorXform))
        {
            if (actorXform.MapID == mapId)
            {
                epicenter = _transform.GetWorldPosition(actorXform, _xformQuery);
                found = true;
                break;
            }
        }

        if (!found)
        {
            var gridQuery = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out _, out _, out var gridXform))
            {
                if (gridXform.MapID == mapId)
                {
                    epicenter = _transform.GetWorldPosition(gridXform, _xformQuery);
                    break;
                }
            }
        }

        StartStationConversionWave(mapId, epicenter, mapIdProto, targetDurationSeconds: 0.35f);
    }

    private bool TryConvertEntityForced(EntityUid ent, WorldConversionMapPrototype mapProto, bool playEffect = false)
    {
        if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return false;

        if (!TryGetConversionCandidate(ent, mapProto, out var conversion))
            return false;

        var (targetEntityProto, isWall) = conversion;

        if (_wallQuery.HasComponent(ent) && _airtightQuery.HasComponent(ent))
        {
            if (!_proto.TryIndex<EntityPrototype>(targetEntityProto, out var targetProto) ||
                !targetProto.TryGetComponent<AirtightComponent>(out _, EntityManager.ComponentFactory))
            {
                return false;
            }
        }

        if (!_xformQuery.TryGetComponent(ent, out var xform))
            return false;

        var coords = xform.Coordinates;
        var rot = xform.LocalRotation;
        var effectProto = playEffect ? ResolveConvertEffect(ent, isWall, mapProto) : null;
        var spawnedEffects = 0;

        if (_doorQuery.HasComponent(ent) && TryConvertMultiTileAirlock(ent, xform, targetEntityProto, effectProto, ref spawnedEffects, 1))
            return true;

        if (!TrySpawnConvertedEntity(ent, targetEntityProto, coords, rot, out _))
            return false;

        if (effectProto != null)
            Spawn(effectProto.Value, coords);

        return true;
    }

    /// <summary>
    /// Принудительно обращает подходящего моба (например, мышь или Иана) в заводную форму с переносом разума игрока.
    /// </summary>
    public bool TryConvertMobEntity(
        EntityUid ent,
        ProtoId<WorldConversionMapPrototype> mapId,
        out EntityUid convertedUid,
        bool playEffect = true)
    {
        convertedUid = default;

        if (!_mobStateQuery.HasComponent(ent) ||
            TerminatingOrDeleted(ent) ||
            EntityManager.IsQueuedForDeletion(ent) ||
            !_proto.TryIndex(mapId, out var mapProto) ||
            !TryGetConversionCandidate(ent, mapProto, out var conversion) ||
            !_xformQuery.TryGetComponent(ent, out var xform))
        {
            return false;
        }

        var coords = xform.Coordinates;
        var rot = xform.LocalRotation;
        var effectProto = playEffect ? ResolveConvertEffect(ent, conversion.IsWall, mapProto) : null;

        if (!TrySpawnConvertedEntity(ent, conversion.TargetProto, coords, rot, out convertedUid))
            return false;

        if (effectProto != null)
            Spawn(effectProto.Value, coords);

        return true;
    }

    /// <summary>
    /// Создаёт обращённую сущность на месте старой, сбрасывает содержимое слотов инвентаря и переносит разум живого игрока.
    /// </summary>
    private bool TrySpawnConvertedEntity(
        EntityUid oldEnt,
        EntProtoId targetProto,
        EntityCoordinates coords,
        Angle rot,
        out EntityUid newEnt)
    {
        if (_container.IsEntityInContainer(oldEnt))
        {
            newEnt = default;
            return false;
        }

        newEnt = Spawn(targetProto, coords);
        _transform.SetLocalRotation(newEnt, rot);

        if (_inventoryQuery.TryGetComponent(oldEnt, out var inventory) &&
            _inventory.TryGetContainerSlotEnumerator(oldEnt, out var slotEnum))
        {
            while (slotEnum.NextItem(out _, out var slot))
            {
                _inventory.TryUnequip(oldEnt, oldEnt, slot.Name, silent: true, force: true, inventory: inventory);
            }
        }

        if (_mobStateQuery.TryGetComponent(oldEnt, out var mobState) &&
            _mobState.IsAlive(oldEnt, mobState) &&
            _mind.TryGetMind(oldEnt, out var mindId, out var mindComp) &&
            mindId != default &&
            mindComp.VisitingEntity == null)
        {
            _mind.TransferTo(mindId, newEnt, mind: mindComp);
            _popup.PopupEntity(Loc.GetString("clockwork-animal-converted-popup"), newEnt, newEnt, PopupType.LargeCaution);
        }

        QueueDel(oldEnt);
        return true;
    }

    private void OnWorldConversionRequested(WorldConversionRequestedEvent ev)
    {
        ConvertArea(ev.Center, ev.Radius, ev.MapId, playEffect: ev.PlayEffect);
    }

    private void OnUseInHand(Entity<WorldConversionOnUseComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        ConvertArea(Transform(args.User).Coordinates, ent.Comp.Radius, ent.Comp.ConversionMap);
        args.Handled = true;
    }

    /// <summary>
    /// Обращает тайлы и сущности в указанном радиусе согласно карте конверсии.
    /// При передаче <paramref name="healTargets"/> и <paramref name="healAmount"/> дополнительно исцеляет подходящие цели.
    /// </summary>
    public void ConvertArea(
        EntityCoordinates center,
        float radius,
        ProtoId<WorldConversionMapPrototype> mapId,
        EntityWhitelist? healTargets = null,
        DamageSpecifier? healAmount = null,
        bool playEffect = true,
        bool ignoreChance = false)
    {
        if (!_proto.TryIndex(mapId, out var mapProto))
            return;

        var mapCoords = _transform.ToMapCoordinates(center);
        var spawnedEffects = 0;

        if (_transform.GetGrid(center) is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var centerTile = _maps.CoordinatesToTile(gridUid, grid, center);
            var intRadius = (int)Math.Ceiling(radius);

            for (var x = -intRadius; x <= intRadius; x++)
            {
                for (var y = -intRadius; y <= intRadius; y++)
                {
                    if (x * x + y * y > radius * radius)
                        continue;

                    var indices = centerTile + new Vector2i(x, y);
                    var tileRef = _maps.GetTileRef(gridUid, grid, indices);

                    if (tileRef.Tile.IsEmpty)
                        continue;

                    var currentDef = (ContentTileDefinition)_tileDef[tileRef.Tile.TypeId];
                    if (mapProto.TileConversions.TryGetValue(currentDef.ID, out var targetTileId))
                    {
                        var targetDef = (ContentTileDefinition)_tileDef[targetTileId];
                        if (targetDef.TileId == tileRef.Tile.TypeId)
                            continue;

                        if (!ignoreChance && mapProto.FloorConversionChance < 1f && !_random.Prob(mapProto.FloorConversionChance))
                            continue;

                        SetConvertedTile(gridUid, grid, indices, new Tile(targetDef.TileId), mapProto.ClearDecalsOnFloorConvert);
                        if (playEffect && spawnedEffects < MaxEffectsPerAreaConversion && mapProto.FloorConvertEffect is { } floorEffect)
                        {
                            Spawn(floorEffect, _maps.GridTileToLocal(gridUid, grid, indices));
                            spawnedEffects++;
                        }
                    }
                    else if (mapProto.DefaultFloorTile != null && currentDef.ID != mapProto.DefaultFloorTile.Value)
                    {
                        var defaultDef = (ContentTileDefinition)_tileDef[mapProto.DefaultFloorTile.Value];
                        if (defaultDef.TileId == tileRef.Tile.TypeId)
                            continue;

                        if (!ignoreChance && mapProto.FloorConversionChance < 1f && !_random.Prob(mapProto.FloorConversionChance))
                            continue;

                        SetConvertedTile(gridUid, grid, indices, new Tile(defaultDef.TileId), mapProto.ClearDecalsOnFloorConvert);
                        if (playEffect && spawnedEffects < MaxEffectsPerAreaConversion && mapProto.FloorConvertEffect is { } floorEffect)
                        {
                            Spawn(floorEffect, _maps.GridTileToLocal(gridUid, grid, indices));
                            spawnedEffects++;
                        }
                    }
                }
            }
        }

        var entities = _lookup.GetEntitiesInRange(mapCoords, radius);
        foreach (var ent in entities)
        {
            if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                continue;

            if (healTargets != null && healAmount != null && _whitelist.IsValid(healTargets, ent))
            {
                _damageable.TryChangeDamage(ent, healAmount);
            }

            var meta = MetaData(ent);
            if (meta.EntityPrototype == null)
                continue;

            var protoId = meta.EntityPrototype.ID;
            if (IsAlreadyConverted(protoId, mapProto))
                continue;

            var targetEntityProto = ResolveTargetPrototype(ent, protoId, mapProto, out var isWall);
            if (targetEntityProto != null && targetEntityProto.Value.Id != protoId)
            {
                // Герметичные стены разрешено заменять только на герметичные стены, чтобы не пробивать обшивку в космос.
                if (_wallQuery.HasComponent(ent) && _airtightQuery.HasComponent(ent))
                {
                    if (!_proto.TryIndex<EntityPrototype>(targetEntityProto.Value, out var targetProto) ||
                        !targetProto.TryGetComponent<AirtightComponent>(out _, EntityManager.ComponentFactory))
                    {
                        continue;
                    }
                }

                var chance = isWall ? mapProto.WallConversionChance : 1f;
                if (mapProto.EntityConversionChances.TryGetValue(protoId, out var customChance))
                    chance = customChance;

                if (chance < 1f && !_random.Prob(chance))
                    continue;

                var xform = Transform(ent);
                var coords = xform.Coordinates;
                var rot = xform.LocalRotation;
                var isMob = _mobStateQuery.HasComponent(ent);
                var effectProto = playEffect && (isMob || spawnedEffects < MaxEffectsPerAreaConversion)
                    ? ResolveConvertEffect(ent, isWall, mapProto)
                    : null;

                // Тройные шлюзы (3x1) заменяются тремя отдельными 1x1 латунными шлюзами по занимаемым тайлам.
                if (_doorQuery.HasComponent(ent) &&
                    TryConvertMultiTileAirlock(ent, xform, targetEntityProto.Value, effectProto, ref spawnedEffects, MaxEffectsPerAreaConversion))
                {
                    continue;
                }

                if (!TrySpawnConvertedEntity(ent, targetEntityProto.Value, coords, rot, out _))
                    continue;

                if (effectProto != null && (isMob || spawnedEffects < MaxEffectsPerAreaConversion))
                {
                    Spawn(effectProto.Value, coords);
                    spawnedEffects++;
                }
            }
        }
    }

    /// <summary>
    /// Подбирает прототип анимации конверсии по типу исходной сущности (стена, шлюз, окно или прочее).
    /// </summary>
    private EntProtoId? ResolveConvertEffect(EntityUid oldEnt, bool isWall, WorldConversionMapPrototype mapProto)
    {
        if (isWall || _wallQuery.HasComponent(oldEnt))
            return mapProto.WallConvertEffect ?? mapProto.EntityConvertEffect;

        if (_doorQuery.HasComponent(oldEnt))
            return mapProto.DoorConvertEffect ?? mapProto.EntityConvertEffect;

        if (_tag.HasTag(oldEnt, WindowTag))
            return mapProto.WindowConvertEffect ?? mapProto.EntityConvertEffect;

        return mapProto.EntityConvertEffect;
    }

    private bool TryConvertMultiTileAirlock(
        EntityUid ent,
        TransformComponent xform,
        EntProtoId targetProto,
        EntProtoId? effectProto,
        ref int spawnedEffects,
        int maxEffects)
    {
        if (xform.GridUid is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        _multiTileBuffer.Clear();
        var centerTile = _maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        var rot = xform.LocalRotation;

        if (_multiTileQuery.TryGetComponent(ent, out var multiTile) && multiTile.ExtraTiles.Count > 0)
        {
            _multiTileBuffer.Add(_maps.GridTileToLocal(gridUid, grid, centerTile));
            foreach (var offset in multiTile.ExtraTiles)
            {
                var rotated = rot.RotateVec(offset);
                var tileOffset = new Vector2i((int)MathF.Round(rotated.X), (int)MathF.Round(rotated.Y));
                _multiTileBuffer.Add(_maps.GridTileToLocal(gridUid, grid, centerTile + tileOffset));
            }
        }
        else if (_fixturesQuery.TryGetComponent(ent, out var fixtures))
        {
            var hasBounds = false;
            var combinedBounds = Box2.UnitCentered;
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                var bounds = fixture.Shape.ComputeAABB(new Transform(Vector2.Zero, Angle.Zero), 0);
                if (!hasBounds)
                {
                    combinedBounds = bounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds = combinedBounds.Union(bounds);
                }
            }

            if (!hasBounds)
                return false;

            var alongX = combinedBounds.Width >= combinedBounds.Height;
            var extent = alongX ? combinedBounds.Width : combinedBounds.Height;
            if (extent <= 1.5f)
                return false;

            var tileCount = Math.Clamp((int)MathF.Round(extent), 2, 3);
            var localAxis = alongX ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
            var axisCenter = alongX
                ? (combinedBounds.Left + combinedBounds.Right) * 0.5f
                : (combinedBounds.Bottom + combinedBounds.Top) * 0.5f;
            var startOffset = axisCenter - (tileCount - 1) * 0.5f;
            var centerGridPos = xform.ParentUid == gridUid
                ? xform.LocalPosition
                : _maps.GridTileToLocal(gridUid, grid, centerTile).Position;

            for (var i = 0; i < tileCount; i++)
            {
                var localOffset = localAxis * (startOffset + i);
                var rotatedOffset = rot.RotateVec(localOffset);
                var tile = _maps.CoordinatesToTile(gridUid, grid, new EntityCoordinates(gridUid, centerGridPos + rotatedOffset));
                var tileCoords = _maps.GridTileToLocal(gridUid, grid, tile);
                if (!_multiTileBuffer.Contains(tileCoords))
                    _multiTileBuffer.Add(tileCoords);
            }
        }
        else
        {
            return false;
        }

        QueueDel(ent);
        foreach (var tileCoords in _multiTileBuffer)
        {
            var spawned = Spawn(targetProto, tileCoords);
            _transform.SetLocalRotation(spawned, rot);
            if (_xformQuery.TryGetComponent(spawned, out var spawnedXform) && !spawnedXform.Anchored)
                _transform.AnchorEntity((spawned, spawnedXform));

            if (effectProto != null && spawnedEffects < maxEffects)
            {
                Spawn(effectProto.Value, tileCoords);
                spawnedEffects++;
            }
        }

        return true;
    }

    private void EnsureCacheForMap(WorldConversionMapPrototype mapProto)
    {
        if (_protoResolveCacheMapId == mapProto.ID)
            return;

        _protoInfoCache.Clear();
        _tileTargetCache.Clear();
        _mapConvertedTargetsCache.Clear();
        _protoResolveCacheMapId = mapProto.ID;

        foreach (var target in mapProto.EntityConversions.Values)
            _mapConvertedTargetsCache.Add(target.Id);
        foreach (var target in mapProto.WallConversions.Values)
            _mapConvertedTargetsCache.Add(target.Id);
        foreach (var target in mapProto.TagConversions.Values)
            _mapConvertedTargetsCache.Add(target.Id);
    }

    private static bool IsProtectedPrototypeId(string protoId)
    {
        return protoId.StartsWith("AsteroidRock", StringComparison.Ordinal) ||
               protoId.StartsWith("IronRock", StringComparison.Ordinal) ||
               protoId.Contains("Indestructible", StringComparison.Ordinal);
    }

    private bool IsProtectedEntity(EntityUid ent, string protoId)
    {
        if (_tag.HasTag(ent, DiagonalTag))
            return true;

        if (IsProtectedPrototypeId(protoId))
            return true;

        if (_wallQuery.HasComponent(ent) && !_damageableQuery.HasComponent(ent))
            return true;

        return false;
    }

    private bool TryGetConversionCandidate(
        EntityUid ent,
        WorldConversionMapPrototype mapProto,
        out (EntProtoId TargetProto, bool IsWall) result)
    {
        result = default;
        if (!_metaQuery.TryGetComponent(ent, out var meta) || meta.EntityPrototype == null)
            return false;

        var protoId = meta.EntityPrototype.ID;
        EnsureCacheForMap(mapProto);

        if (!_protoInfoCache.TryGetValue(protoId, out var info))
        {
            var isProtectedById = IsProtectedPrototypeId(protoId);
            var isAlreadyConverted = !isProtectedById && IsAlreadyConverted(protoId, mapProto);
            EntProtoId? targetProto = null;
            var isWall = false;

            if (!isProtectedById && !isAlreadyConverted)
            {
                var resolved = ResolvePrototypeOnly(protoId, mapProto, out isWall);
                if (resolved != null && resolved.Value.Id != protoId)
                    targetProto = resolved.Value;
            }

            info = new ProtoConversionInfo(targetProto, isWall, isProtectedById, isAlreadyConverted);
            _protoInfoCache[protoId] = info;
        }

        if (info.IsProtectedById || info.IsAlreadyConverted)
            return false;

        if (_wallQuery.HasComponent(ent) && !_damageableQuery.HasComponent(ent))
            return false;

        TagComponent? tagComp = null;
        if (_tagQuery.TryGetComponent(ent, out tagComp) && tagComp.Tags.Contains(DiagonalTag))
            return false;

        if (info.TargetProto != null)
        {
            result = (info.TargetProto.Value, info.IsWall);
            return true;
        }

        // Проверяем fallback по тегам конкретной сущности без повторного обхода дерева прототипов.
        if (mapProto.TagConversions.Count > 0 && tagComp != null)
        {
            foreach (var (tag, tagTarget) in mapProto.TagConversions)
            {
                if (tagComp.Tags.Contains(tag) && tagTarget.Id != protoId)
                {
                    result = (tagTarget, false);
                    return true;
                }
            }
        }

        return false;
    }

    private bool IsAlreadyConverted(string protoId, WorldConversionMapPrototype mapProto)
    {
        if (AlreadyConvertedPrototypes.Contains(protoId) || _mapConvertedTargetsCache.Contains(protoId))
            return true;

        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(protoId))
        {
            if (AlreadyConvertedPrototypes.Contains(parent.ID))
                return true;
        }

        return false;
    }

    private EntProtoId? ResolvePrototypeOnly(string protoId, WorldConversionMapPrototype mapProto, out bool isWall)
    {
        if (mapProto.EntityConversions.TryGetValue(protoId, out var directTarget))
        {
            isWall = false;
            return directTarget;
        }

        if (mapProto.WallConversions.TryGetValue(protoId, out var wallTarget))
        {
            isWall = true;
            return wallTarget;
        }

        EntProtoId? fallbackParentTarget = null;
        var fallbackIsWall = false;
        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(protoId))
        {
            // При множественном наследовании стеклянные шлюзы имеют приоритет над базовым Airlock.
            if (parent.ID == "AirlockGlass" && mapProto.EntityConversions.TryGetValue("AirlockGlass", out var glassTarget))
            {
                isWall = false;
                return glassTarget;
            }

            if (fallbackParentTarget != null)
                continue;

            if (mapProto.EntityConversions.TryGetValue(parent.ID, out var parentEntityTarget))
            {
                fallbackParentTarget = parentEntityTarget;
                fallbackIsWall = false;
            }
            else if (mapProto.WallConversions.TryGetValue(parent.ID, out var parentWallTarget))
            {
                fallbackParentTarget = parentWallTarget;
                fallbackIsWall = true;
            }
        }

        if (fallbackParentTarget != null)
        {
            isWall = fallbackIsWall;
            return fallbackParentTarget;
        }

        isWall = false;
        return null;
    }

    private EntProtoId? ResolveTargetPrototype(EntityUid ent, string protoId, WorldConversionMapPrototype mapProto, out bool isWall)
    {
        if (IsProtectedEntity(ent, protoId))
        {
            isWall = false;
            return null;
        }

        var protoTarget = ResolvePrototypeOnly(protoId, mapProto, out isWall);
        if (protoTarget != null)
            return protoTarget;

        foreach (var (tag, tagTarget) in mapProto.TagConversions)
        {
            if (_tag.HasTag(ent, tag))
            {
                isWall = false;
                return tagTarget;
            }
        }

        isWall = false;
        return null;
    }
}
