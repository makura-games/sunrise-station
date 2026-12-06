using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using System.Numerics;
using System.Diagnostics;
using System.Linq;
using Content.Server.Decals;
using Content.Server._Sunrise.Doors.Components;
using Content.Server.Atmos.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.Audio;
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
    private readonly HashSet<EntityUid> _targetGridsBuffer = new();

    private readonly Queue<(EntityUid GridUid, Vector2i Indices, Tile Tile, Tile OriginalTile)> _pendingWaveTilesQueue =
        new();

    private readonly Queue<EntityUid> _pendingEntitiesQueue = new();
    private readonly Dictionary<string, ProtoConversionInfo> _protoInfoCache = new();
    private readonly Dictionary<int, Tile?> _tileTargetCache = new();
    private readonly HashSet<string> _mapConvertedTargetsCache = new();
    private readonly HashSet<NetUserId> _waveHitSessions = new();
    private readonly List<(Vector2i GridIndices, Tile Tile)> _waveTileBatch = new();
    private double _waveTileMillisecondsPerTile = 0.025;
    private readonly List<EntityUid> _prepGrids = new();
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
    private uint _activeWaveId;
    private MapId _waveMapId;
    private Vector2 _waveEpicenter;
    private ProtoId<WorldConversionMapPrototype>? _waveMapProtoId;
    private float _waveStepInterval = DefaultWaveStepIntervalSeconds;
    private float _waveStepTimer;
    private int _waveCurrentRing;
    private int _waveRingCount;

    private const int WaveTileBatchSize = 256;
    private const double WaveTileBatchMilliseconds = 2;
    private const double WaveTickMilliseconds = 20;
    private const int MinimumWaveWorkSteps = 2048;
    private const int MaximumWaveWorkSteps = 262144;
    private const int WaveWorkStepsPerTile = 64;
    private const int ExpensiveEntityCost = 32;
    private const int WavePreparationStepsPerBatch = 64;
    private const int MaxEffectsPerAreaConversion = 64;
    private const float WaveRingStep = 1f;
    private const float DefaultWaveTargetDuration = 19.0f;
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

    /// <summary>Число тайлов, записанных последним Update.</summary>
    public int LastUpdateTileCount { get; private set; }

    /// <summary>Наибольший пакет тайлов последнего Update.</summary>
    public int LastUpdateLargestTileBatch { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WorldConversionRequestedEvent>(OnWorldConversionRequested);
        SubscribeLocalEvent<WorldConversionWaveRequestedEvent>(OnWaveRequested);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<MoveEvent>(OnWaveEntityMoved);
    }

    private void OnWaveEntityMoved(ref MoveEvent args)
    {
        if (!_waveActive || args.Component.MapID != _waveMapId || _waveVisitedEntities.Contains(args.Sender))
            return;
        if (_container.IsEntityOrParentInContainer(args.Sender) && !_waveLight.TryGetLight(args.Sender, out _))
            return;
        var distance = Vector2.Distance(_transform.GetWorldPosition(args.Component), _waveEpicenter);
        if (distance > WaveFrontRadius)
        {
            DeferWaveEntity(args.Sender, distance);
            return;
        }
        if (_waveVisitedEntities.Add(args.Sender))
            _pendingEntitiesQueue.Enqueue(args.Sender);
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
        if (_waveActive && _targetGridsBuffer.Contains(args.Entity) &&
            _gridQuery.TryComp(args.Entity, out var changedGrid) && _waveMapProtoId is { } waveMap &&
            _proto.TryIndex(waveMap, out var mapProto))
        {
            foreach (var change in args.Changes)
            {
                if (_conversionTileWrites.Contains((args.Entity, change.GridIndices)))
                    continue;
                var position = _transform.ToMapCoordinates(
                    _maps.GridTileToLocal(args.Entity, changedGrid, change.GridIndices)).Position;
                var distance = Vector2.Distance(position, _waveEpicenter);
                if (distance <= WaveFrontRadius)
                {
                    _waveVisitedTiles.Add((args.Entity, change.GridIndices));
                    continue;
                }
                if (distance > _waveMaxRadius || change.NewTile.IsEmpty ||
                    ResolveTileTarget(change.NewTile.TypeId, mapProto) is not { } target)
                    continue;

                // Уже просмотренный сектор мог содержать латунь или пустоту и не иметь отложенной записи.
                DeferWaveTile(args.Entity, change.GridIndices, target, change.NewTile, distance);
            }
        }

        if (_conversionTileWrites.Count == 0)
            return;

        _changedDecalTiles.Clear();
        _touchedDecalChunks.Clear();

        foreach (var change in args.Changes)
        {
            if (change.NewTile.IsEmpty || !_conversionTileWrites.Contains((args.Entity, change.GridIndices)))
                continue;

            _changedDecalTiles.Add(change.GridIndices);
            _touchedDecalChunks.Add(
                ChunkEntitySystem.GetChunkIndices(new Vector2(change.GridIndices.X, change.GridIndices.Y)));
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
                var tilePos = new Vector2i((int)MathF.Floor(decal.Coordinates.X),
                    (int)MathF.Floor(decal.Coordinates.Y));
                if (_changedDecalTiles.Contains(tilePos))
                    _decalsToRemove.Add(id);
            }

            if (_decalsToRemove.Count == 0)
                continue;

            var started = Stopwatch.GetTimestamp();
            _waveRemovedDecals += _decals.RemoveDecals(args.Entity, chunkIdx, _decalsToRemove);
            _waveDecalTicks += Stopwatch.GetTimestamp() - started;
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
                                         _pendingWaveTilesQueue.Count > 0 ||
                                         _pendingEntitiesQueue.Count > 0;

    public void ClearPendingConversions()
    {
        if (_waveStarted)
            LogWaveMetrics();
        RaiseLocalEvent(new WorldConversionWaveStoppedEvent());
        _conversionTileWrites.Clear();
        _pendingWaveTilesQueue.Clear();
        _pendingEntitiesQueue.Clear();
        _prepGrids.Clear();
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
        _waveMapId = MapId.Nullspace;
        _waveMapProtoId = null;
        _waveStepTimer = 0f;
        _waveCurrentRing = 0;
        _waveRingCount = 0;
        _waveSettings = null;
        _waveUser = null;
        _waveMaxRadius = 0;
        _waveHitSessions.Clear();
        _waveVisitedEntities.Clear();
        _waveVisitedTiles.Clear();
        _waveStarted = false;
        _sectorCandidates.Clear();
        _sectorTiles.Clear();
        _sectorBox = null;
        _sectorEntities.Clear();
        _waveTileBatch.Clear();
        _waveRingSectors.Clear();
        _waveScannedSectors.Clear();
        _waveDeferredEntities.Clear();
        _waveDeferredEntityRings.Clear();
        _waveDeferredTiles.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        LastUpdateWorkSteps = 0;
        LastUpdateTileCount = 0;
        LastUpdateLargestTileBatch = 0;
        LastUpdateElapsedMilliseconds = 0;
        if (!_waveActive)
            return;
        var budget = new WorldConversionWorkBudget(GetWaveWorkSteps(frameTime), WaveTickMilliseconds);
        try
        {
            UpdateConversion(frameTime, budget);
        }
        finally
        {
            PublishWaveProgress();
            LastUpdateWorkSteps = budget.SpentSteps;
            LastUpdateElapsedMilliseconds = budget.ElapsedMilliseconds;
            _waveMaxUpdateMilliseconds = Math.Max(_waveMaxUpdateMilliseconds, LastUpdateElapsedMilliseconds);
        }
    }

    /// <summary>Масштабирует пропускную способность по площади фронта и целевой радиальной скорости.</summary>
    private int GetWaveWorkSteps(float frameTime)
    {
        if (!_waveActive)
            return MinimumWaveWorkSteps;

        var speed = WaveRingStep / _waveStepInterval;
        // Включаем отставание, чтобы после тяжёлого кольца догнать график в пределах временного бюджета.
        var radialStep = Math.Max(WaveRingStep,
            speed * (frameTime + Math.Min(_waveStepTimer, 4 * _waveStepInterval)));
        var radius = (_waveCurrentRing + 1) * WaveRingStep;
        var area = MathF.PI * radialStep * (2 * radius + radialStep);
        return (int)Math.Clamp(MathF.Ceiling(area * WaveWorkStepsPerTile),
            MinimumWaveWorkSteps, MaximumWaveWorkSteps);
    }

    private void UpdateConversion(float frameTime, WorldConversionWorkBudget budget)
    {
        if (_activeBulkMapId is not { } conversionMap)
            return;
        if (!_maps.MapExists(_waveMapId) || !_proto.TryIndex(conversionMap, out var mapProto))
        {
            ClearPendingConversions();
            return;
        }

        _waveStepTimer += frameTime;
        // Время записи тайлов и синхронных обработчиков входит в тот же бюджет, что подготовка и замены.
        var remainingEntityCost = budget.MaxSteps * ExpensiveEntityCost;
        while (budget.TrySpend())
        {
            if (_wavePreparing)
            {
                var started = Stopwatch.GetTimestamp();
                StepWavePreparation(mapProto, budget);
                _wavePreparationTicks += Stopwatch.GetTimestamp() - started;
            }

            ProcessWaveTiles(budget);
            ProcessWaveEntities(mapProto, budget, ref remainingEntityCost);

            if (_wavePreparing || _pendingWaveTilesQueue.Count > 0 ||
                _pendingEntitiesQueue.Count > 0)
            {
                if (remainingEntityCost <= 0)
                    return;
                continue;
            }

            if (!_waveActive || _waveStepTimer < _waveStepInterval)
                return;

            // Очереди опустели: подтверждаем кольцо в том же тике и используем остаток бюджета.
            _waveStepTimer -= _waveStepInterval;
            _waveCurrentRing++;
            if (_waveCurrentRing >= _waveRingCount)
            {
                ClearPendingConversions();
                return;
            }

            BeginRingPreparation(mapProto);
        }
    }

    /// <summary>Записывает небольшой пакет в пределах оставшегося бюджета, учитывая стоимость обработчиков SetTiles.</summary>
    private void ProcessWaveTiles(WorldConversionWorkBudget budget)
    {
        if (!_pendingWaveTilesQueue.TryPeek(out var first) || budget.RemainingMilliseconds <= 0)
            return;

        if (!_gridQuery.TryComp(first.GridUid, out var grid) || TerminatingOrDeleted(first.GridUid) ||
            EntityManager.IsQueuedForDeletion(first.GridUid))
        {
            _pendingWaveTilesQueue.Dequeue();
            return;
        }

        // Один вызов SetTiles неделим: выбираем размер по фактической стоимости предыдущих пакетов.
        var available = Math.Min(WaveTileBatchMilliseconds, budget.RemainingMilliseconds);
        var batchSize = (int)Math.Clamp(available / _waveTileMillisecondsPerTile, 1, WaveTileBatchSize);
        _waveTileBatch.Clear();
        while (_waveTileBatch.Count < batchSize && _pendingWaveTilesQueue.TryPeek(out var entry) &&
               entry.GridUid == first.GridUid && budget.TrySpend())
        {
            _pendingWaveTilesQueue.Dequeue();
            if (_maps.GetTileRef(entry.GridUid, grid, entry.Indices).Tile != entry.OriginalTile)
                continue;
            _waveTileBatch.Add((entry.Indices, entry.Tile));
        }

        if (_waveTileBatch.Count == 0)
            return;

        if (_waveClearDecals)
        {
            foreach (var (indices, _) in _waveTileBatch)
                _conversionTileWrites.Add((first.GridUid, indices));
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            _maps.SetTiles(first.GridUid, grid, _waveTileBatch);
        }
        finally
        {
            var elapsed = Stopwatch.GetTimestamp() - started;
            var milliseconds = elapsed * 1000.0 / Stopwatch.Frequency;
            _waveTileTicks += elapsed;
            _waveTileBatchCount++;
            _waveTileCount += _waveTileBatch.Count;
            _waveMaxTileBatchMilliseconds = Math.Max(_waveMaxTileBatchMilliseconds, milliseconds);
            LastUpdateTileCount += _waveTileBatch.Count;
            LastUpdateLargestTileBatch = Math.Max(LastUpdateLargestTileBatch, _waveTileBatch.Count);
            // Удорожание учитываем сразу; оценку снижаем плавно, чтобы не создавать следующий большой выброс.
            _waveTileMillisecondsPerTile = Math.Max(milliseconds / _waveTileBatch.Count,
                _waveTileMillisecondsPerTile * 0.9);
            _conversionTileWrites.Clear();
            _waveTileBatch.Clear();
        }
    }

    private void ProcessWaveEntities(WorldConversionMapPrototype mapProto,
        WorldConversionWorkBudget budget,
        ref int remainingCost)
    {
        while (remainingCost > 0 && budget.TrySpend() && _pendingEntitiesQueue.TryDequeue(out var ent))
        {
            if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                continue;
            if (!_xformQuery.TryComp(ent, out var xform) || xform.MapID != _waveMapId)
            {
                _waveVisitedEntities.Remove(ent);
                continue;
            }
            var distance = Vector2.Distance(_transform.GetWorldPosition(xform), _waveEpicenter);
            if (distance > WaveFrontRadius)
            {
                // Объект мог отойти после постановки в очередь; повторного spatial lookup уже не будет.
                _waveVisitedEntities.Remove(ent);
                DeferWaveEntity(ent, distance);
                continue;
            }

            if (TryComp<ActorComponent>(ent, out var actor) && _waveHitSessions.Add(actor.PlayerSession.UserId))
            {
                RaiseLocalEvent(new WorldConversionWavePlayerReachedEvent(mapProto.ID, actor.PlayerSession));
                if (_waveSettings is { } presentation)
                    _entityEffects.TryApplyEffects(ent, presentation.PlayerEffects, user: _waveUser);
            }

            var contained = _container.IsEntityOrParentInContainer(ent);
            if (contained && !_waveLight.TryGetLight(ent, out _))
                continue;

            var result = GetWaveEntityResult(ent, mapProto);
            var replacement = !contained && result == WorldConversionEntityResult.Replaced;
            var heavyCost = GetEntityConversionCost(ent) * ExpensiveEntityCost;
            var reached = new WorldConversionEntityReachedEvent(ent,
                mapProto.ID,
                result,
                _waveApplyEntityEffects && !contained);
            var effectsStarted = Stopwatch.GetTimestamp();
            RaiseLocalEvent(reached);
            ApplyWaveEnvironment(ent, result, reached);
            if (!contained && result != WorldConversionEntityResult.Protected &&
                !TerminatingOrDeleted(ent) && !EntityManager.IsQueuedForDeletion(ent) &&
                _waveSettings is { Effects.Length: > 0 } settings &&
                _whitelist.CheckBoth(ent, settings.EffectsBlacklist, settings.EffectsWhitelist))
            {
                _entityEffects.TryApplyEffects(ent, settings.Effects, user: _waveUser);
                reached.HasExpensiveEffects = true;
            }
            _waveEffectsTicks += Stopwatch.GetTimestamp() - effectsStarted;
            _waveLightTicks += reached.LightProcessingTicks;
            _waveTintTicks += reached.TintProcessingTicks;
            if (replacement && !TerminatingOrDeleted(ent))
            {
                var replacementStarted = Stopwatch.GetTimestamp();
                TryConvertEntityForced(ent,
                    mapProto,
                    playEffect: _waveApplyEntityEffects && _mobStateQuery.HasComponent(ent));
                _waveReplacementTicks += Stopwatch.GetTimestamp() - replacementStarted;
                _waveReplacementCount++;
            }

            // Окраска и свет дешевле Spawn; стоимость культовых эффектов сообщает их обработчик.
            remainingCost -= replacement || reached.HasExpensiveEffects ? heavyCost : 1;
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

    /// <summary>Запускает волну по гридам станции; общие параметры доступны через TryStartWave.</summary>
    public void StartStationConversionWave(
        MapId mapId,
        Vector2 epicenterWorldPos,
        ProtoId<WorldConversionMapPrototype> mapIdProto,
        float targetDurationSeconds = DefaultWaveTargetDuration,
        bool applyEntityEffects = false,
        float? radius = null)
    {
        TryStartWave(new MapCoordinates(epicenterWorldPos, mapId), mapIdProto, new WorldConversionWaveSettings
        {
            Duration = targetDurationSeconds,
            ApplyEntityEffects = applyEntityEffects,
            StationOnly = true,
            ReplaceActive = true,
            Radius = radius,
        });
    }

    private const float WaveSectorSize = 8f;
    [Dependency] private SharedPointLightSystem _waveLight = default!;
    private readonly HashSet<EntityUid> _sectorEntities = new();
    private readonly Queue<EntityUid> _sectorCandidates = new();
    private readonly Queue<(EntityUid Grid, TileRef Tile)> _sectorTiles = new();
    private Box2? _sectorBox;
    private int _sectorGridCursor;
    private readonly HashSet<EntityUid> _waveVisitedEntities = new();
    private readonly HashSet<(EntityUid, Vector2i)> _waveVisitedTiles = new();
    private readonly List<Vector2i> _waveRingSectors = new();
    private readonly HashSet<Vector2i> _waveScannedSectors = new();
    private readonly Dictionary<int, List<EntityUid>> _waveDeferredEntities = new();
    private readonly Dictionary<EntityUid, int> _waveDeferredEntityRings = new();
    private readonly Dictionary<int, List<(EntityUid GridUid, Vector2i Indices, Tile Tile, Tile OriginalTile)>>
        _waveDeferredTiles = new();
    private int _waveSectorCursor;
    private float _waveCompletedRadius;
    private bool _waveClearDecals;
    private bool _waveStarted;

    private void BeginRingPreparation(WorldConversionMapPrototype mapProto)
    {
        _waveRingSectors.Clear();
        _waveSectorCursor = 0;
        var outer = WaveFrontRadius;
        var inner = _waveCurrentRing * WaveRingStep;
        var extent = (int)MathF.Ceiling(outer / WaveSectorSize);
        // Геометрия кольца не вызывает ECS. Внутренний диск перепрыгиваем сразу.
        for (var x = -extent; x < extent; x++)
        {
            var nearestX = (x < 0 ? -x - 1 : x) * WaveSectorSize;
            var height = MathF.Sqrt(Math.Max(0, outer * outer - nearestX * nearestX)) / WaveSectorSize;
            var yMax = (int)MathF.Ceiling(height);
            for (var y = (int)MathF.Floor(-height); y < yMax; y++)
            {
                var lower = new Vector2(x, y) * WaveSectorSize;
                var box = new Box2(lower, lower + new Vector2(WaveSectorSize));
                var closest = Vector2.Clamp(Vector2.Zero, box.BottomLeft, box.TopRight);
                var farthest = Vector2.Max(Vector2.Abs(box.BottomLeft), Vector2.Abs(box.TopRight));
                if (farthest.LengthSquared() < inner * inner)
                {
                    var innerHeight = MathF.Sqrt(Math.Max(0, inner * inner - farthest.X * farthest.X)) / WaveSectorSize;
                    y = Math.Max(y, (int)MathF.Ceiling(innerHeight) - 2);
                    continue;
                }
                if (closest.LengthSquared() <= outer * outer)
                    _waveRingSectors.Add(new Vector2i(x, y));
            }
        }
        if (_waveDeferredEntities.Remove(_waveCurrentRing, out var entities))
        {
            foreach (var entity in entities)
            {
                if (_waveDeferredEntityRings.TryGetValue(entity, out var ring) && ring == _waveCurrentRing)
                {
                    _waveDeferredEntityRings.Remove(entity);
                    _sectorCandidates.Enqueue(entity);
                }
            }
        }
        if (_waveDeferredTiles.Remove(_waveCurrentRing, out var tiles))
        {
            foreach (var tile in tiles)
            {
                if (!_gridQuery.TryComp(tile.GridUid, out var grid))
                    continue;
                // Фронт достиг отложенного тайла; последующее сканирование сектора не должно добавить его повторно.
                _waveVisitedTiles.Add((tile.GridUid, tile.Indices));
                // До прихода фронта игроки и взрывы могли изменить отложенный тайл.
                var current = _maps.GetTileRef(tile.GridUid, grid, tile.Indices).Tile;
                if (!current.IsEmpty && ResolveTileTarget(current.TypeId, mapProto) is { } target)
                    _pendingWaveTilesQueue.Enqueue((tile.GridUid, tile.Indices, target, current));
            }
        }
        _wavePreparing = true;
    }

    private void DeferWaveTile(EntityUid gridUid, Vector2i indices, Tile target, Tile original, float distance)
    {
        var ring = Math.Max(_waveCurrentRing + 1, (int)MathF.Ceiling(distance / WaveRingStep) - 1);
        if (!_waveDeferredTiles.TryGetValue(ring, out var tiles))
        {
            tiles = new();
            _waveDeferredTiles[ring] = tiles;
        }
        var conversion = (gridUid, indices, target, original);
        for (var i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].GridUid != gridUid || tiles[i].Indices != indices)
                continue;
            tiles[i] = conversion;
            return;
        }
        tiles.Add(conversion);
    }

    private void DeferWaveEntity(EntityUid uid, float distance)
    {
        if (distance > _waveMaxRadius)
            return;
        var ring = Math.Max(_waveCurrentRing + 1, (int)MathF.Ceiling(distance / WaveRingStep) - 1);
        if (ring >= _waveRingCount ||
            _waveDeferredEntityRings.TryGetValue(uid, out var previous) && previous <= ring)
            return;
        _waveDeferredEntityRings[uid] = ring;
        if (!_waveDeferredEntities.TryGetValue(ring, out var entities))
        {
            entities = new List<EntityUid>();
            _waveDeferredEntities[ring] = entities;
        }
        entities.Add(uid);
    }

    private void StepWavePreparation(WorldConversionMapPrototype mapProto, WorldConversionWorkBudget budget)
    {
        if (!_waveStarted)
        {
            _waveStarted = true;
            var started = new WorldConversionWaveStartedEvent(
                _waveMapProtoId!.Value,
                _waveMapId,
                _waveEpicenter,
                0,
                _waveMaxRadius,
                WaveRingStep / _waveStepInterval,
                !_waveFastMode);
            if (started.ShowVisual && _waveSettings?.Visual is { } visual)
                started.VisualWaveId = _expandingWave.SpawnWave(_waveMapId, _waveEpicenter, 0,
                    _waveMaxRadius, started.Speed, visual, trackWaveId: true, controlled: true);
            if (_waveSettings is { } settings)
            {
                if (settings.StartSound is { } sound)
                {
                    var startStream = _waveAudio.PlayGlobal(sound, _waveGlobalStartSound ? Filter.Broadcast() : Filter.BroadcastMap(_waveMapId), false);
                    if (startStream != null)
                    {
                        var ignore = EnsureComp<IgnoreAudioModifiersComponent>(startStream.Value.Entity);
                        Dirty(startStream.Value.Entity, ignore);
                    }
                }
                if (settings.StartPlayerEffects.Length > 0)
                {
                    var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
                    while (players.MoveNext(out var player, out _, out var xform))
                    {
                        if (xform.MapID == _waveMapId)
                            _entityEffects.TryApplyEffects(player, settings.StartPlayerEffects, user: _waveUser);
                    }
                }
            }
            RaiseLocalEvent(started);
            _activeWaveId = started.VisualWaveId;
        }

        var outer = WaveFrontRadius;
        var preparationEnd = budget.SpentSteps + WavePreparationStepsPerBatch;
        while (budget.SpentSteps < preparationEnd && budget.TrySpend())
        {
            if (_sectorCandidates.TryDequeue(out var uid))
            {
                if (!_xformQuery.TryComp(uid, out var xform) || xform.MapID != _waveMapId ||
                    _waveVisitedEntities.Contains(uid) ||
                    _container.IsEntityOrParentInContainer(uid) && !_waveLight.TryGetLight(uid, out _))
                    continue;
                var distance = Vector2.Distance(_transform.GetWorldPosition(xform), _waveEpicenter);
                if (distance > outer)
                {
                    DeferWaveEntity(uid, distance);
                    continue;
                }
                _waveVisitedEntities.Add(uid);
                _pendingEntitiesQueue.Enqueue(uid);
                continue;
            }

            if (_sectorTiles.TryDequeue(out var entry))
            {
                if (!_gridQuery.TryComp(entry.Grid, out var grid))
                    continue;
                var tile = _maps.GetTileRef(entry.Grid, grid, entry.Tile.GridIndices);
                var position = _transform.ToMapCoordinates(_maps.GridTileToLocal(entry.Grid, grid, tile.GridIndices))
                    .Position;
                if (!_waveVisitedTiles.Add((entry.Grid, tile.GridIndices)) || tile.Tile.IsEmpty ||
                    ResolveTileTarget(tile.Tile.TypeId, mapProto) is not { } target)
                    continue;
                var conversion = (entry.Grid, tile.GridIndices, target, tile.Tile);
                var distance = Vector2.Distance(position, _waveEpicenter);
                if (distance > _waveMaxRadius)
                    continue;
                if (distance <= outer)
                    _pendingWaveTilesQueue.Enqueue(conversion);
                else
                    DeferWaveTile(entry.Grid, tile.GridIndices, target, tile.Tile, distance);
                continue;
            }

            if (_sectorBox is { } active)
            {
                if (_sectorGridCursor < _prepGrids.Count)
                {
                    var gridUid = _prepGrids[_sectorGridCursor++];
                    if (!_gridQuery.TryComp(gridUid, out var grid) || TerminatingOrDeleted(gridUid) ||
                        !_xformQuery.TryComp(gridUid, out var gridXform) || gridXform.MapID != _waveMapId)
                        continue;
                    var tiles = _maps.GetTilesIntersecting(gridUid, grid, active);
                    while (tiles.MoveNext(out var tile))
                        _sectorTiles.Enqueue((gridUid, tile));
                    continue;
                }

                _sectorBox = null;
                // Очереди применяются после ограниченной партии подготовки в этом же Update.
            }

            if (_waveSectorCursor >= _waveRingSectors.Count)
            {
                _wavePreparing = false;
                return;
            }
            var sector = _waveRingSectors[_waveSectorCursor++];
            if (!_waveScannedSectors.Add(sector))
                continue;
            var lower = _waveEpicenter + (Vector2)sector * WaveSectorSize;
            var box = new Box2(lower, lower + new Vector2(WaveSectorSize));
            _sectorBox = box;
            _sectorGridCursor = 0;
            _sectorEntities.Clear();
            // Каждый сектор запрашивается один раз; дальние результаты ждут своего кольца.
            var lookupStarted = Stopwatch.GetTimestamp();
            _lookup.GetEntitiesIntersecting(_waveMapId, box, _sectorEntities, LookupFlags.All);
            _waveLookupTicks += Stopwatch.GetTimestamp() - lookupStarted;
            _waveLookupCount++;
            foreach (var entity in _sectorEntities)
                _sectorCandidates.Enqueue(entity);
        }
    }

    private void SetConvertedTile(EntityUid gridUid,
        MapGridComponent grid,
        Vector2i indices,
        Tile tile,
        bool clearDecals)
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

    private WorldConversionEntityResult GetWaveEntityResult(EntityUid uid, WorldConversionMapPrototype map)
    {
        if (HasComp<GodmodeComponent>(uid))
            return WorldConversionEntityResult.Protected;
        if (!_metaQuery.TryComp(uid, out var meta) || meta.EntityPrototype == null)
            return WorldConversionEntityResult.Protected;
        var id = meta.EntityPrototype.ID;
        EnsureCacheForMap(map);
        if (_mapConvertedTargetsCache.Contains(id))
            return WorldConversionEntityResult.AlreadyConverted;
        // Выбор кандидата заполняет кэш: одинаковые предметы не обходят родителей заново ради tint.
        var candidate = TryGetConversionCandidate(uid, map, out _);
        if (_protoInfoCache[id].IsProtectedById || _wallQuery.HasComp(uid) && !_damageableQuery.HasComp(uid) ||
            _tag.HasTag(uid, DiagonalTag))
            return WorldConversionEntityResult.Protected;
        return candidate
            ? WorldConversionEntityResult.Replaced
            : WorldConversionEntityResult.NoAnalogue;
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
            TryConvertMultiTileAirlock(ent, xform, targetEntityProto, effectProto, ref spawnedEffects, 1, mapProto) is
                { } converted)
            return converted;

        if (!TrySpawnConvertedEntity(ent, targetEntityProto, coords, rot, out _, mapProto))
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
        out EntityUid newEnt,
        WorldConversionMapPrototype? waveMap = null)
        => TryReplaceEntities(oldEnt, targetProto, [coords], rot, Transform(oldEnt).Anchored, out newEnt, waveMap);

    /// <summary>Готовит все замены до удаления оригинала и откатывает содержимое при отказе.</summary>
    private bool TryReplaceEntities(
        EntityUid oldEnt,
        EntProtoId targetProto,
        IReadOnlyList<EntityCoordinates> locations,
        Angle rotation,
        bool anchor,
        out EntityUid newEnt,
        WorldConversionMapPrototype? waveMap = null)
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
            if (waveMap != null)
                _waveVisitedEntities.Add(uid);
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
            if (waveMap != null)
            {
                foreach (var replacement in prepared)
                {
                    var reached = new WorldConversionEntityReachedEvent(replacement, waveMap.ID,
                        WorldConversionEntityResult.Replaced, false);
                    RaiseLocalEvent(reached);
                    ApplyWaveEnvironment(replacement, WorldConversionEntityResult.Replaced, reached);
                }
            }
            if (transferredMind != null && _waveVisitedEntities.Contains(oldEnt) && _waveSettings is { } settings)
                _entityEffects.TryApplyEffects(first, settings.MindTransferredEffects, user: _waveUser);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to convert {ToPrettyString(oldEnt)} to {targetProto}: {e}");
            // Ошибка обработчика после фиксации не отменяет уже выполненную замену.
            return committed;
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
                            Log.Error(
                                $"Failed to restore {ToPrettyString(item)} into {container.ID} on {ToPrettyString(oldEnt)}");
                    }
                }

                foreach (var replacement in prepared)
                {
                    if (waveMap != null)
                        _waveVisitedEntities.Remove(replacement);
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

                        if (!ignoreChance && mapProto.FloorConversionChance < 1f &&
                            !_random.Prob(mapProto.FloorConversionChance))
                            continue;

                        SetConvertedTile(gridUid,
                            grid,
                            indices,
                            new Tile(targetDef.TileId),
                            mapProto.ClearDecalsOnFloorConvert);
                        if (playEffect && spawnedEffects < MaxEffectsPerAreaConversion &&
                            mapProto.FloorConvertEffect is { } floorEffect)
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

                        if (!ignoreChance && mapProto.FloorConversionChance < 1f &&
                            !_random.Prob(mapProto.FloorConversionChance))
                            continue;

                        SetConvertedTile(gridUid,
                            grid,
                            indices,
                            new Tile(defaultDef.TileId),
                            mapProto.ClearDecalsOnFloorConvert);
                        if (playEffect && spawnedEffects < MaxEffectsPerAreaConversion &&
                            mapProto.FloorConvertEffect is { } floorEffect)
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
                    TryConvertMultiTileAirlock(ent,
                        xform,
                        targetEntityProto.Value,
                        effectProto,
                        ref spawnedEffects,
                        MaxEffectsPerAreaConversion) != null)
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
        int maxEffects,
        WorldConversionMapPrototype? waveMap = null)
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
                var tile = _maps.CoordinatesToTile(gridUid,
                    grid,
                    new EntityCoordinates(gridUid, centerGridPos + rotatedOffset));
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
        if (!TryReplaceEntities(ent, targetProto, locations, rot, true, out _, waveMap))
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
            var isAlreadyConverted = _mapConvertedTargetsCache.Contains(protoId);
            var isProtectedById = !isAlreadyConverted && IsAlreadyConverted(protoId, mapProto);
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

    private EntProtoId? ResolveTargetPrototype(EntityUid ent,
        string protoId,
        WorldConversionMapPrototype mapProto,
        out bool isWall)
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
