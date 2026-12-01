using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using System.Numerics;
using System.Linq;
using Content.Server.Decals;
using Content.Server._Sunrise.Doors.Components;
using Content.Server.Atmos.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Decals;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Content.Shared.Whitelist;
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
    private const float DefaultWaveStepIntervalSeconds = 0.16f;
    private const float FastWaveStepIntervalSeconds = 0.01f;
    private const float FastWaveDurationThresholdSeconds = 0.5f;
    private const float ForcedWaveDurationSeconds = 0.35f;
    private const float MinimumWaveExtent = 1.5f;

    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IRobustRandom _random = default!;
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
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityQuery<DecalChunkComponent> _decalChunkQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private SharedMindSystem _mind = default!;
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
    private readonly Dictionary<int, List<(EntityUid GridUid, Vector2i Indices, Tile Tile, Tile OriginalTile)>> _waveTileRings = new();
    private readonly Dictionary<int, List<EntityUid>> _waveEntityRings = new();
    private readonly HashSet<NetUserId> _waveHitSessions = new();
    private readonly Dictionary<EntityUid, List<(Vector2i GridIndices, Tile Tile)>> _waveRingTilesByGrid = new();
    private readonly List<EntityUid> _prepGrids = new();
    private readonly WorldConversionEntityIndex _waveChildren = new();
    private int _prepEntityCursor;
    private int _prepEntityLimit;
    private readonly WorldConversionEntityIndex _waveActors = new();
    private int _ringActorIndex;
    private int _ringActorLimit;
    private int _ringTileIndex;
    private int _ringEntityIndex;
    private bool _ringStarted;
    private bool _ringEffectsDone;
    private int _ringPriorityIndex;
    private Vector2? _ringEntityPosition;
    private readonly HashSet<(EntityUid Grid, Vector2i Indices)> _conversionTileWrites = new();
    private readonly HashSet<Vector2i> _changedDecalTiles = new();
    private readonly HashSet<Vector2i> _touchedDecalChunks = new();
    private readonly List<ushort> _decalsToRemove = new();
    private readonly List<Vector2i> _neighborTileOffsetBuffer = new();
    private ProtoId<WorldConversionMapPrototype>? _protoResolveCacheMapId;
    private ProtoId<WorldConversionMapPrototype>? _activeBulkMapId;
    private bool _wavePreparing;
    private bool _waveActive;
    private bool _waveFastMode;
    private bool _waveApplyEntityEffects;
    private bool _wavePreferTilesThisTick = true;
    private uint _activeWaveId;
    private MapId _waveMapId;
    private Vector2 _waveEpicenter;
    private ProtoId<WorldConversionMapPrototype>? _waveMapProtoId;
    private float _waveTargetDuration = DefaultWaveTargetDuration;
    private float _waveStepInterval = DefaultWaveStepIntervalSeconds;
    private float _waveStepTimer;
    private int _waveCurrentRing;
    private int _waveRingCount;
    private int _prepGridIndex;
    private bool _prepGridInitialized;
    private int _prepChunkX;
    private int _prepChunkY;
    private int _prepChunkMinY;
    private int _prepChunkMaxX;
    private int _prepChunkMaxY;
    private long _prepChunkTileIndex;
    private int _prepChunkSize;
    private bool _prepChunkActive;
    private bool _prepGridTilesDone;
    private int _prepMaxRing = -1;
    private Matrix3x2 _prepGridMatrix;

    private const int MaxTilesPerTick = 180;
    private const int FastMaxTilesPerTick = 250;
    private const int MaxEntityCostPerTick = 12;
    private const int FastMaxEntityCostPerTick = 24;
    private const int MaxEffectsPerAreaConversion = 64;
    private const float WaveRingStep = 2.5f;
    private const float DefaultWaveTargetDuration = 19.0f;
    private const float MinWaveStepInterval = 0.24f;
    private const float MaxWaveStepInterval = 0.40f;
    private const float PriorityPlayerRadius = 18f;
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<TagPrototype> DiagonalTag = "Diagonal";

    /// <summary>
    /// Число кооперативных шагов последнего Update, включая подготовку и обработчики фронта.
    /// </summary>
    public int LastUpdateWorkSteps { get; private set; }

    /// <summary>
    /// Время последнего Update фронта, включая неделимые вызовы ECS и обработчики событий.
    /// </summary>
    public double LastUpdateElapsedMilliseconds { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WorldConversionRequestedEvent>(OnWorldConversionRequested);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        EntityManager.ComponentAdded += OnIndexedComponentAdded;
        EntityManager.ComponentRemoved += OnIndexedComponentRemoved;
    }

    public override void Shutdown()
    {
        EntityManager.ComponentAdded -= OnIndexedComponentAdded;
        EntityManager.ComponentRemoved -= OnIndexedComponentRemoved;
        base.Shutdown();
    }

    private void OnIndexedComponentAdded(AddedComponentEventArgs args)
    {
        if (args.BaseArgs.Component is ActorComponent)
            _waveActors.Add(args.BaseArgs.Owner);
        if (args.BaseArgs.Component is TransformComponent)
            _waveChildren.Add(args.BaseArgs.Owner);
    }

    private void OnIndexedComponentRemoved(RemovedComponentEventArgs args)
    {
        if (args.BaseArgs.Component is ActorComponent)
            _waveActors.Remove(args.BaseArgs.Owner);
        if (args.BaseArgs.Component is TransformComponent)
            _waveChildren.Remove(args.BaseArgs.Owner);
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
                _decals.RemoveDecal(args.Entity, chunkIdx, id);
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
        _waveActors.Clear();
        _waveChildren.Clear();
    }

    /// <summary>
    /// Очищает очередь поэтапной и волновой конверсии станции.
    /// </summary>
    public bool HasPendingConversions => _wavePreparing || _waveActive ||
        _pendingWaveTilesQueue.Count > 0 || _priorityEntitiesQueue.Count > 0 || _pendingEntitiesQueue.Count > 0;

    public void ClearPendingConversions()
    {
        RaiseLocalEvent(new WorldConversionWaveStoppedEvent());
        _conversionTileWrites.Clear();
        _pendingWaveTilesQueue.Clear();
        _priorityEntitiesQueue.Clear();
        _pendingEntitiesQueue.Clear();
        _prepGrids.Clear();
        _prepEntityCursor = 0;
        _prepEntityLimit = 0;
        _activeBulkMapId = null;

        if (_activeWaveId != 0)
        {
            _expandingWave.StopWave(_activeWaveId);
            _activeWaveId = 0;
        }

        _wavePreparing = false;
        _waveActive = false;
        _waveFastMode = false;
        _waveApplyEntityEffects = false;
        _wavePreferTilesThisTick = true;
        _waveMapId = MapId.Nullspace;
        _waveMapProtoId = null;
        _waveTargetDuration = DefaultWaveTargetDuration;
        _waveStepTimer = 0f;
        _waveCurrentRing = 0;
        _waveRingCount = 0;
        _prepGridIndex = 0;
        _prepGridInitialized = false;
        _prepGridTilesDone = false;
        _prepMaxRing = -1;
        _ringStarted = false;
        _ringEffectsDone = false;
        _ringActorIndex = 0;
        _ringTileIndex = 0;
        _ringEntityIndex = 0;
        _ringPriorityIndex = 0;
        _ringEntityPosition = null;
        _waveHitSessions.Clear();
        _waveRingTilesByGrid.Clear();
        _waveTileRings.Clear();
        _waveEntityRings.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var budget = new WorldConversionWorkBudget();
        LastUpdateWorkSteps = 0;
        try
        {
            UpdateConversion(frameTime, budget);
        }
        finally
        {
            LastUpdateWorkSteps = budget.SpentSteps;
            LastUpdateElapsedMilliseconds = budget.ElapsedMilliseconds;
        }
    }

    private void UpdateConversion(float frameTime, WorldConversionWorkBudget budget)
    {
        if (_wavePreparing && _waveMapProtoId != null)
        {
            if (!_proto.TryIndex(_waveMapProtoId.Value, out var prepProto))
            {
                ClearPendingConversions();
                return;
            }

            StepWavePreparation(prepProto, budget);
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
            if (_waveCurrentRing < _waveRingCount && (_ringStarted || _waveStepTimer >= _waveStepInterval))
            {
                if (ProcessWaveRing(_waveCurrentRing, budget))
                {
                    _waveStepTimer = MathF.Min(_waveStepTimer - _waveStepInterval, _waveStepInterval);
                    _waveCurrentRing++;
                }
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

            while (tickTiles < tileBudget && _pendingWaveTilesQueue.Count > 0 && budget.TrySpend() &&
                   _pendingWaveTilesQueue.TryDequeue(out var tileEntry))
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

            var costBudget = _waveFastMode ? FastMaxEntityCostPerTick : MaxEntityCostPerTick;
            var spentCost = 0;

            while (spentCost < costBudget &&
                   budget.TrySpend() &&
                   TryDequeueConversionEntity(out var ent))
            {
                if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                    continue;

                var cost = GetEntityConversionCost(ent);
                var spawnMobEffect = _waveApplyEntityEffects && _mobStateQuery.HasComponent(ent);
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
    /// Запускает расширяющуюся круговую волну конвертации станции от заданного эпицентра (от выбранного источника):
    /// подготовка раскладывается на тики без стартового фриза, а полы и сущности обрабатываются порционно в <see cref="Update"/>.
    /// </summary>
    public void StartStationConversionWave(
        MapId mapId,
        Vector2 epicenterWorldPos,
        ProtoId<WorldConversionMapPrototype> mapIdProto,
        float targetDurationSeconds = DefaultWaveTargetDuration,
        bool applyEntityEffects = false)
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
        _waveFastMode = targetDurationSeconds < FastWaveDurationThresholdSeconds;
        _waveApplyEntityEffects = applyEntityEffects;
        _wavePreparing = true;
        _prepGridIndex = 0;
        _prepGridInitialized = false;
        _prepGridTilesDone = false;
        _prepEntityCursor = 0;
        _prepEntityLimit = _waveChildren.Count;
        _prepMaxRing = -1;

        // Подготовка начинается в Update и использует общий бюджет, включая быстрый режим.
    }

    private void StepWavePreparation(WorldConversionMapPrototype mapProto, WorldConversionWorkBudget budget)
    {
        while (_prepGridIndex < _prepGrids.Count && budget.TrySpend())
        {
            var gridUid = _prepGrids[_prepGridIndex];
            if (TerminatingOrDeleted(gridUid) || EntityManager.IsQueuedForDeletion(gridUid) ||
                !_gridQuery.TryComp(gridUid, out var grid) || !_xformQuery.TryComp(gridUid, out var gridXform))
            {
                FinishPreparationGrid();
                continue;
            }

            _prepGridMatrix = _transform.GetWorldMatrix(gridXform, _xformQuery);
            if (!_prepGridInitialized)
            {
                // Пустой чанк стоит один шаг; список всех чанков заранее не создаётся.
                var bounds = grid.LocalAABB;
                _prepChunkSize = ResolvePreparationChunkSize(grid);
                var chunkWorldSize = (float) grid.TileSize * _prepChunkSize;
                _prepChunkX = (int) MathF.Floor(bounds.Left / chunkWorldSize);
                _prepChunkY = _prepChunkMinY = (int) MathF.Floor(bounds.Bottom / chunkWorldSize);
                _prepChunkMaxX = (int) MathF.Ceiling(bounds.Right / chunkWorldSize) - 1;
                _prepChunkMaxY = (int) MathF.Ceiling(bounds.Top / chunkWorldSize) - 1;
                _prepChunkActive = false;
                _prepGridTilesDone = bounds.IsEmpty();
                _prepGridInitialized = true;
            }

            while (!_prepGridTilesDone)
            {
                if (!_prepChunkActive)
                {
                    if (!budget.TrySpend())
                        return;
                    if (!_maps.HasChunk(gridUid, grid, new Vector2i(_prepChunkX, _prepChunkY)))
                    {
                        AdvancePreparationChunk();
                        continue;
                    }
                    _prepChunkActive = true;
                    _prepChunkTileIndex = 0;
                }
                if (!budget.TrySpend())
                    return;
                var indices = new Vector2i(
                    _prepChunkX * _prepChunkSize + (int) (_prepChunkTileIndex / _prepChunkSize),
                    _prepChunkY * _prepChunkSize + (int) (_prepChunkTileIndex % _prepChunkSize));
                if (++_prepChunkTileIndex >= (long) _prepChunkSize * _prepChunkSize)
                {
                    _prepChunkActive = false;
                    AdvancePreparationChunk();
                }
                var tile = _maps.GetTileRef(gridUid, grid, indices).Tile;
                if (tile.IsEmpty || ResolveTileTarget(tile.TypeId, mapProto) is not { } target)
                    continue;
                var localCenter = ((Vector2) indices + new Vector2(0.5f)) * grid.TileSize;
                var ring = (int) (Vector2.Distance(Vector2.Transform(localCenter, _prepGridMatrix), _waveEpicenter) / WaveRingStep);
                EnsureWaveRingCapacity(ring);
                _waveTileRings[ring].Add((gridUid, indices, target, tile));
                _prepMaxRing = Math.Max(_prepMaxRing, ring);
            }

            FinishPreparationGrid();
        }
        if (_prepGridIndex < _prepGrids.Count)
            return;

        // Верхняя граница снимка фиксирована: новые дети не перезапускают оплаченный префикс.
        while (_prepEntityCursor < _prepEntityLimit)
        {
            if (!budget.TrySpend())
                return;
            if (_waveChildren[_prepEntityCursor++] is not { } child ||
                TerminatingOrDeleted(child) || EntityManager.IsQueuedForDeletion(child) ||
                !_xformQuery.TryComp(child, out var childXform) || !_targetGridsBuffer.Contains(childXform.ParentUid) ||
                !TryGetConversionCandidate(child, mapProto, out _))
                continue;
            var worldPos = _transform.GetWorldPosition(childXform, _xformQuery);
            var ring = (int) (Vector2.Distance(worldPos, _waveEpicenter) / WaveRingStep);
            EnsureWaveRingCapacity(ring);
            _waveEntityRings[ring].Add(child);
            _prepMaxRing = Math.Max(_prepMaxRing, ring);
        }
        FinalizeWavePreparation();
    }

    private void FinishPreparationGrid()
    {
        _prepGridIndex++;
        _prepGridInitialized = false;
    }

    private void AdvancePreparationChunk()
    {
        if (++_prepChunkY <= _prepChunkMaxY)
            return;
        _prepChunkY = _prepChunkMinY;
        _prepGridTilesDone = ++_prepChunkX > _prepChunkMaxX;
    }

    private int ResolvePreparationChunkSize(MapGridComponent grid)
    {
        // Размер чанка закрыт движком: находим границу через публичное преобразование за <= 16 вызовов.
        var lower = 1;
        var upper = (int) ushort.MaxValue;
        while (lower < upper)
        {
            var middle = lower + (upper - lower) / 2;
            if (_maps.GridTileToChunkIndices(grid, new Vector2i(middle, 0)).X > 0)
                upper = middle;
            else
                lower = middle + 1;
        }
        return lower;
    }

    private void FinalizeWavePreparation()
    {
        _wavePreparing = false;
        _prepGrids.Clear();

        if (_prepMaxRing < 0)
        {
            ClearPendingConversions();
            return;
        }

        _waveActive = true;
        _waveRingCount = _prepMaxRing + 1;
        _waveCurrentRing = 0;
        _wavePreferTilesThisTick = true;

        var minInterval = _waveFastMode ? FastWaveStepIntervalSeconds : MinWaveStepInterval;
        _waveStepInterval = Math.Clamp(_waveTargetDuration / Math.Max(1, _waveRingCount), minInterval, MaxWaveStepInterval);
        _waveStepTimer = _waveStepInterval; // Запускаем 0-е кольцо на первом же тике после подготовки.

        var started = new WorldConversionWaveStartedEvent(
            _waveMapProtoId!.Value, _waveMapId, _waveEpicenter,
            WaveRingStep + 0.75f, _waveRingCount * WaveRingStep + 1.0f,
            WaveRingStep / _waveStepInterval, !_waveFastMode);
        RaiseLocalEvent(started);
        _activeWaveId = started.VisualWaveId;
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
        if (_waveTileRings.ContainsKey(ringIndex))
            return;
        _waveTileRings.Add(ringIndex, new List<(EntityUid, Vector2i, Tile, Tile)>());
        _waveEntityRings.Add(ringIndex, new List<EntityUid>());
    }

    private bool ProcessWaveRing(int ringIndex, WorldConversionWorkBudget budget)
    {
        if (!_ringStarted)
        {
            EnsureWaveRingCapacity(ringIndex);
            _playerPosBuffer.Clear();
            _ringActorLimit = _waveActors.Count;
            _ringStarted = true;
        }
        var radiusSquared = MathF.Pow((ringIndex + 1) * WaveRingStep, 2);
        while (_ringActorIndex < _ringActorLimit)
        {
            if (!budget.TrySpend())
                return false;
            if (_waveActors[_ringActorIndex++] is not { } uid ||
                !TryComp<ActorComponent>(uid, out var actor) || !_xformQuery.TryComp(uid, out var xform) ||
                xform.MapID != _waveMapId || TerminatingOrDeleted(uid))
                continue;
            var position = _transform.GetWorldPosition(xform, _xformQuery);
            _playerPosBuffer.Add(position);
            if ((position - _waveEpicenter).LengthSquared() <= radiusSquared && _waveHitSessions.Add(actor.PlayerSession.UserId))
                RaiseLocalEvent(new WorldConversionWavePlayerReachedEvent(_waveMapProtoId!.Value, actor.PlayerSession));
        }

        if (!_ringEffectsDone)
        {
            var advanced = new WorldConversionWaveAdvancedEvent(
                _waveMapProtoId!.Value, _waveMapId, _waveEpicenter, radiusSquared, _waveApplyEntityEffects, budget);
            RaiseLocalEvent(advanced);
            if (advanced.HasPendingWork)
                return false;
            _ringEffectsDone = true;
        }

        var tiles = _waveTileRings[ringIndex];
        while (_ringTileIndex < tiles.Count)
        {
            if (!budget.TrySpend())
                return false;
            _pendingWaveTilesQueue.Enqueue(tiles[_ringTileIndex++]);
        }

        var entities = _waveEntityRings[ringIndex];
        while (_ringEntityIndex < entities.Count)
        {
            if (!budget.TrySpend())
                return false;
            var uid = entities[_ringEntityIndex];
            if (_ringEntityPosition == null && _xformQuery.TryComp(uid, out var xform))
                _ringEntityPosition = _transform.GetWorldPosition(xform, _xformQuery);
            var priority = false;
            while (_ringEntityPosition is { } position && _ringPriorityIndex < _playerPosBuffer.Count)
            {
                if (!budget.TrySpend())
                    return false;
                if ((position - _playerPosBuffer[_ringPriorityIndex++]).LengthSquared() <= PriorityPlayerRadius * PriorityPlayerRadius)
                {
                    priority = true;
                    break;
                }
            }
            (priority ? _priorityEntitiesQueue : _pendingEntitiesQueue).Enqueue(uid);
            _ringEntityIndex++;
            _ringEntityPosition = null;
            _ringPriorityIndex = 0;
        }

        _waveTileRings.Remove(ringIndex);
        _waveEntityRings.Remove(ringIndex);
        _ringActorIndex = _ringTileIndex = _ringEntityIndex = 0;
        _ringEffectsDone = _ringStarted = false;
        return true;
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

        StartStationConversionWave(mapId, epicenter, mapIdProto, targetDurationSeconds: ForcedWaveDurationSeconds);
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
                !targetProto.TryComp<AirtightComponent>(out _, EntityManager.ComponentFactory))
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

        if (_doorQuery.HasComponent(ent) &&
            TryConvertMultiTileAirlock(ent, xform, targetEntityProto, effectProto, ref spawnedEffects, 1) is { } converted)
            return converted;

        if (!TrySpawnConvertedEntity(ent, targetEntityProto, coords, rot, out _))
            return false;

        if (effectProto != null)
            Spawn(effectProto.Value, coords);

        return true;
    }

    /// <summary>
    /// Принудительно обращает подходящего моба в новую форму с переносом разума игрока.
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
        => TryReplaceEntities(oldEnt, targetProto, [coords], rot, Transform(oldEnt).Anchored, out newEnt);

    /// <summary>Готовит все замены до удаления оригинала и откатывает содержимое при отказе.</summary>
    private bool TryReplaceEntities(
        EntityUid oldEnt,
        EntProtoId targetProto,
        IReadOnlyList<EntityCoordinates> locations,
        Angle rotation,
        bool anchor,
        out EntityUid newEnt)
    {
        newEnt = default;
        if (_container.IsEntityInContainer(oldEnt) || !_proto.HasIndex(targetProto) ||
            TerminatingOrDeleted(oldEnt) || EntityManager.IsQueuedForDeletion(oldEnt))
            return false;

        var prepared = new List<EntityUid>();
        var contents = new Dictionary<BaseContainer, EntityUid[]>();
        var inventorySlots = new List<string>();
        var committed = false;
        EntityUid? transferredMind = null;
        EntityUid SpawnPrepared(EntityCoordinates location)
        {
            var uid = EntityManager.CreateEntityUninitialized(targetProto.Id, location, rotation: rotation);
            prepared.Add(uid);
            EntityManager.InitializeAndStartEntity(uid, _transform.ToMapCoordinates(location).MapId);
            return uid;
        }
        try
        {
            // Сначала создаём и проверяем весь комплект, включая остатки стаков.
            foreach (var location in locations)
            {
                var replacement = SpawnPrepared(location);
                if (anchor && !Transform(replacement).Anchored)
                    _transform.AnchorEntity(replacement, Transform(replacement));
                if (TerminatingOrDeleted(replacement) || EntityManager.IsQueuedForDeletion(replacement) ||
                    (anchor && !Transform(replacement).Anchored))
                    return false;
            }
            var first = prepared[0];
            if (TryComp<StackComponent>(oldEnt, out var oldStack))
            {
                if (!TryComp<StackComponent>(first, out var newStack))
                    return false;
                var maxCount = _stack.GetMaxCount(newStack);
                if (maxCount <= 0 || oldStack.Count <= 0)
                    return false;
                var remaining = oldStack.Count;
                _stack.SetCount((first, newStack), Math.Min(remaining, maxCount));
                remaining -= newStack.Count;
                while (remaining > 0)
                {
                    var remainder = SpawnPrepared(locations[0]);
                    var count = Math.Min(remaining, maxCount);
                    _stack.SetCount((remainder, Comp<StackComponent>(remainder)), count);
                    if (TerminatingOrDeleted(remainder) || EntityManager.IsQueuedForDeletion(remainder))
                        return false;
                    remaining -= count;
                }
            }

            _inventoryQuery.TryComp(oldEnt, out var inventory);
            if (inventory != null && _inventory.TryGetContainerSlotEnumerator(oldEnt, out var slots))
            {
                while (slots.NextItem(out _, out var slot))
                {
                    inventorySlots.Add(slot.Name);
                    if (_container.TryGetContainer(oldEnt, slot.Name, out var container))
                        contents.TryAdd(container, container.ContainedEntities.ToArray());
                }
            }
            // Органы моба остаются в исходном теле; у машин сохраняем все контейнеры.
            if (!_mobStateQuery.HasComp(oldEnt) && TryComp<ContainerManagerComponent>(oldEnt, out var manager))
            {
                foreach (var container in _container.GetAllContainers(oldEnt, manager))
                    contents.TryAdd(container, container.ContainedEntities.ToArray());
            }
            foreach (var (container, items) in contents)
            {
                foreach (var item in items)
                {
                    if (!_container.CanRemove(item, container))
                        return false;
                }
            }

            foreach (var slot in inventorySlots)
            {
                if (!_inventory.TryUnequip(oldEnt, oldEnt, slot, silent: true, force: true, inventory: inventory))
                    return false;
            }
            foreach (var container in contents.Keys)
            {
                _container.EmptyContainer(container, force: true, destination: locations[0]);
                if (container.ContainedEntities.Count != 0)
                    return false;
            }

            if (_mobStateQuery.TryComp(oldEnt, out var mobState) && _mobState.IsAlive(oldEnt, mobState) &&
                _mind.TryGetMind(oldEnt, out var mindId, out var mind) && mind.VisitingEntity == null)
            {
                transferredMind = mindId;
                _mind.TransferTo(mindId, first, mind: mind);
                if (mind.OwnedEntity != first)
                    return false;
                RaiseLocalEvent(new WorldConversionMindTransferredEvent(first));
            }
            if (prepared.Any(uid => TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid)))
                return false;

            newEnt = first;
            QueueDel(oldEnt);
            committed = true;
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to convert {ToPrettyString(oldEnt)} to {targetProto}: {e}");
            return false;
        }
        finally
        {
            if (!committed)
            {
                newEnt = default;
                if (transferredMind is { } mind)
                    _mind.TransferTo(mind, oldEnt);
                foreach (var (container, items) in contents)
                {
                    foreach (var item in items)
                    {
                        if (!container.ContainedEntities.Contains(item) &&
                            !_container.Insert(item, container, force: true))
                            Log.Error($"Failed to restore {ToPrettyString(item)} into {container.ID} on {ToPrettyString(oldEnt)}");
                    }
                }
                foreach (var replacement in prepared)
                {
                    if (!TerminatingOrDeleted(replacement))
                        Del(replacement);
                }
            }
        }
    }

    private void OnWorldConversionRequested(WorldConversionRequestedEvent ev)
    {
        ConvertArea(ev.Center, ev.Radius, ev.MapId, playEffect: ev.PlayEffect);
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

        EnsureCacheForMap(mapProto);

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
                        !targetProto.TryComp<AirtightComponent>(out _, EntityManager.ComponentFactory))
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
                    TryConvertMultiTileAirlock(ent, xform, targetEntityProto.Value, effectProto, ref spawnedEffects, MaxEffectsPerAreaConversion) != null)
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

    private bool? TryConvertMultiTileAirlock(
        EntityUid ent,
        TransformComponent xform,
        EntProtoId targetProto,
        EntProtoId? effectProto,
        ref int spawnedEffects,
        int maxEffects)
    {
        if (xform.GridUid is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return null;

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
                var location = _maps.GridTileToLocal(gridUid, grid, centerTile + tileOffset);
                if (!_multiTileBuffer.Contains(location))
                    _multiTileBuffer.Add(location);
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
                return null;

            var alongX = combinedBounds.Width >= combinedBounds.Height;
            var extent = alongX ? combinedBounds.Width : combinedBounds.Height;
            if (extent <= MinimumWaveExtent)
                return null;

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
            return null;
        }

        // Буфер копируем: события спавна могут запустить вложенную конверсию.
        var locations = _multiTileBuffer.ToArray();
        if (!TryReplaceEntities(ent, targetProto, locations, rot, true, out _))
            return false;
        foreach (var tileCoords in locations)
        {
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

    private bool IsProtectedEntity(EntityUid ent, string protoId, WorldConversionMapPrototype mapProto)
    {
        if (_tag.HasTag(ent, DiagonalTag))
            return true;

        if (IsAlreadyConverted(protoId, mapProto))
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
            var isProtectedById = IsAlreadyConverted(protoId, mapProto);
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
        if (_mapConvertedTargetsCache.Contains(protoId))
            return true;

        // Ближайшая явная политика побеждает: разрушаемая ветвь может снять защиту базы,
        // но более близкий защищённый потомок вновь защищает собственную ветвь.
        var level = new List<string> { protoId };
        var visited = new HashSet<string>();
        while (level.Count > 0)
        {
            var next = new List<string>();
            var exception = false;
            foreach (var id in level)
            {
                if (!visited.Add(id))
                    continue;
                if (mapProto.ProtectedPrototypes.Contains(id))
                    return true;
                exception |= mapProto.ProtectionExceptions.Contains(id);
                if (_proto.TryIndex<EntityPrototype>(id, out var prototype) && prototype.Parents != null)
                    next.AddRange(prototype.Parents);
                else if (_proto.TryGetMapping<EntityPrototype>(id, out var mapping))
                {
                    // Абстрактные родители не имеют экземпляра EntityPrototype, но сохраняют исходную связь наследования.
                    if (mapping.TryGet<ValueDataNode>("parent", out var single))
                        next.Add(single.Value);
                    else if (mapping.TryGet<SequenceDataNode>("parent", out var parents))
                    {
                        foreach (var parent in parents)
                        {
                            if (parent is ValueDataNode value)
                                next.Add(value.Value);
                        }
                    }
                }
            }
            if (exception)
                return false;
            level = next;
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

        foreach (var priority in mapProto.ParentConversionPriority)
        {
            foreach (var (parentId, _) in _proto.EnumerateAllParents<EntityPrototype>(protoId))
            {
                if (parentId != priority.Id)
                    continue;
                if (mapProto.EntityConversions.TryGetValue(priority, out var priorityTarget))
                {
                    isWall = false;
                    return priorityTarget;
                }
                if (mapProto.WallConversions.TryGetValue(priority, out priorityTarget))
                {
                    isWall = true;
                    return priorityTarget;
                }
            }
        }

        EntProtoId? fallbackParentTarget = null;
        var fallbackIsWall = false;
        foreach (var (parentId, _) in _proto.EnumerateAllParents<EntityPrototype>(protoId))
        {
            if (fallbackParentTarget != null)
                continue;

            if (mapProto.EntityConversions.TryGetValue(parentId, out var parentEntityTarget))
            {
                fallbackParentTarget = parentEntityTarget;
                fallbackIsWall = false;
            }
            else if (mapProto.WallConversions.TryGetValue(parentId, out var parentWallTarget))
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
        if (IsProtectedEntity(ent, protoId, mapProto))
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
