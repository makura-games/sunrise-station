using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.CCVar;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Pinpointer;
using Content.Shared.Speech;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Effects;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;


namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Клиентская система динамической реверберации, определяющая тип акустической зоны
/// по маякам навигации и покрытиям, площадь помещения и степень поглощения звука обстановкой.
/// </summary>
public sealed partial class RoomReverbSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private const float MinDiffusion = 0.9f;
    private const float MaxReflectionGain = 1f;
    private const int SoftRadius = 4;
    private const float SeatSoftness = 0.04f;
    private const float TableSoftness = 0.02f;
    private const float MaxSoftness = 0.6f;
    private const int ChurnLimit = 200;

    private static readonly TimeSpan DoorwayHold = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ZoneScanInterval = TimeSpan.FromSeconds(0.45);
    private static readonly TimeSpan SoftnessInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ChurnInterval = TimeSpan.FromSeconds(5);

    private static readonly Vector2i[] CardinalDirs =
    [
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    ];

    private EntityQuery<AirlockComponent> _airlockQuery;
    private EntityQuery<DoorComponent> _doorQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<NavMapBeaconComponent> _beaconQuery;

    private TimeSpan _lastInRoom;
    private TimeSpan _nextZoneScan;
    private TimeSpan _nextSoftnessScan;
    private TimeSpan _nextChurnReport;

    private RoomZoneSnapshot _cachedZone;
    private float _cachedSoftness;
    private bool _efxUnsupported;
    private int _applyCalls;

    private EntityUid? _lastGrid;
    private Vector2i _lastTile;

    private readonly Dictionary<int, TileAcousticKind> _tileKinds = [];
    private readonly HashSet<Entity<StrapComponent>> _seats = [];
    private readonly HashSet<Entity<ClimbableComponent>> _tables = [];
    private readonly HashSet<string> _dryFiles = [];
    private readonly HashSet<Vector2i> _visitedTiles = [];
    private readonly Queue<Vector2i> _bfsQueue = [];

    private float _volume = 1f;
    private EntityUid? _auxiliary;
    private EntityUid? _effect;
    private ReverbSettings? _current;

    /// <summary>
    /// Принудительные параметры реверберации для отладки через консольную команду.
    /// </summary>
    public ReverbSettings? Forced;

    /// <summary>
    /// Текущие активные параметры реверберации.
    /// </summary>
    public ReverbSettings? Current => _current;

    /// <summary>
    /// Количество активных источников звука, подключённых к слоту реверберации.
    /// </summary>
    public int AttachedSources { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        UpdatesOutsidePrediction = true;
        UpdatesAfter.Add(typeof(AudioSystem));

        _airlockQuery = GetEntityQuery<AirlockComponent>();
        _doorQuery = GetEntityQuery<DoorComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _beaconQuery = GetEntityQuery<NavMapBeaconComponent>();

        if (!_cfg.IsCVarRegistered(SunriseCCVars.RoomReverbVolume.Name))
        {
            _cfg.RegisterCVar(
                SunriseCCVars.RoomReverbVolume.Name,
                SunriseCCVars.RoomReverbVolume.DefaultValue,
                SunriseCCVars.RoomReverbVolume.Flags);
        }

        Subs.CVar(_cfg, SunriseCCVars.RoomReverbVolume, value => _volume = value, true);

        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnProtoReload);

        if (!_console.AvailableCommands.ContainsKey("reverb_debug"))
            _console.RegisterCommand("reverb_debug", OnReverbDebugCommand);

        RebuildDryFiles();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_console.AvailableCommands.ContainsKey("reverb_debug"))
            _console.UnregisterCommand("reverb_debug");

        Clear(deleteSlot: true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        UpdateZoneCache();
        UpdateSoftnessCache();

        var wanted = Forced ?? GetWanted();

        if (wanted != null)
            _lastInRoom = _timing.RealTime;
        else if (_volume > 0f && _current != null && IsBetweenRooms() && _timing.RealTime < _lastInRoom + DoorwayHold)
            wanted = _current;

        ReportChurn();

        if (wanted == null)
        {
            Clear();
            return;
        }
        if (_volume <= 0f)
        {
            Clear();
            return;
        }

        TryUpdateReverb(wanted.Value);
    }
    private void OnPlayerDetached(LocalPlayerDetachedEvent args)
    {
        Clear(deleteSlot: true);
    }

    private void OnProtoReload(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<SpeechSoundsPrototype>() && !args.WasModified<SoundCollectionPrototype>())
            return;

        RebuildDryFiles();

        if (_current != null)
        {
            DetachSources();
            AttachedSources = 0;
            AttachActiveSources();
        }
    }

    private void OnReverbDebugCommand(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 0 && args[0] == "force")
        {
            Forced = Forced == null
                ? new ReverbSettings("Bathroom", 1.5f, 2.5f, 1.2f)
                : null;
            shell.WriteLine($"Forced reverb: {(Forced != null ? "ON (Bathroom)" : "OFF")}");
            return;
        }

        shell.WriteLine(
            $"Zone={_cachedZone.ReverbId}, Beacon={_cachedZone.BeaconLabel ?? "NONE"}, RoomSize={_cachedZone.RoomSize}, " +
            $"VacuumExp={_cachedZone.VacuumExposure:F2}, Softness={_cachedSoftness:F2}, Current={_current?.Preset ?? "NONE"}, " +
            $"Sources={AttachedSources}, Volume={_volume:F2}");
    }

    /// <summary>
    /// Пытается применить целевые параметры реверберации и подключить активные источники звука.
    /// </summary>
    /// <returns><see langword="true"/>, если эффект успешно применён; иначе <see langword="false"/>.</returns>
    public bool TryUpdateReverb(ReverbSettings settings)
    {
        if (!CanApplySettings(settings))
            return false;

        return DoApplySettings(settings);
    }

    /// <summary>
    /// Проверяет возможность инициализации слота OpenAL EFX и применения параметров реверберации.
    /// </summary>
    /// <returns><see langword="true"/>, если слот готов к работе; иначе <see langword="false"/>.</returns>
    public bool CanApplySettings(ReverbSettings settings)
    {
        if (_volume <= 0f)
            return false;

        return TryEnsureSlot();
    }

    /// <summary>
    /// Применяет параметры реверберации к слоту OpenAL EFX и привязывает активные звуковые источники.
    /// </summary>
    /// <returns><see langword="true"/>, если настройки успешно применены; иначе <see langword="false"/>.</returns>
    public bool DoApplySettings(ReverbSettings settings)
    {
        if (settings != _current && !ApplyReverb(settings))
        {
            Clear();
            return false;
        }

        if (_current == null)
        {
            Clear();
            return false;
        }

        AttachActiveSources();
        return true;
    }

    /// <summary>
    /// Вычисляет целевые параметры реверберации для текущей акустической зоны и положения слушателя.
    /// </summary>
    /// <returns>Параметры реверберации <see cref="ReverbSettings"/> или <see langword="null"/>, если эффект не требуется.</returns>
    public ReverbSettings? GetWanted()
    {
        if (_volume <= 0f)
            return null;

        if (_player.LocalEntity is { } local)
        {
            if (_mobState.IsCritical(local) &&
                _proto.TryIndex(RoomReverbPrototype.Critical, out var critReverb) &&
                critReverb.Tiers.Count > 0)
            {
                var critTier = critReverb.TierFor(1);
                return new ReverbSettings(
                    critTier.Preset,
                    critReverb.Amount * _volume,
                    critTier.DecayScale,
                    critTier.DelayScale);
            }

            if (_cachedZone.RoomSize <= 0 &&
                !_cachedZone.IsDoorway &&
                _inventory.TryGetSlotEntity(local, "head", out _) &&
                _proto.TryIndex(RoomReverbPrototype.Vacuum, out var vacReverb) &&
                vacReverb.Tiers.Count > 0)
            {
                var vacTier = vacReverb.TierFor(1);
                return new ReverbSettings(
                    vacTier.Preset,
                    vacReverb.Amount * _volume,
                    vacTier.DecayScale,
                    vacTier.DelayScale);
            }
        }

        var reverbId = string.IsNullOrEmpty(_cachedZone.ReverbId.Id)
            ? RoomReverbPrototype.Default
            : _cachedZone.ReverbId;

        if (!_proto.TryIndex(reverbId, out var reverb) || reverb.Tiers.Count == 0)
        {
            if (!_proto.TryIndex(RoomReverbPrototype.Default, out reverb) || reverb.Tiers.Count == 0)
                return null;
        }

        if (_cachedZone.RoomSize < reverb.MinRoomTiles)
            return null;

        if (_cachedZone.VacuumExposure > reverb.MaxVacuumExposure)
            return null;

        if (_cachedSoftness >= reverb.MaxSoftnessCutoff)
            return null;

        var tier = reverb.TierFor(_cachedZone.RoomSize);
        var damping = MathF.Round((1f - _cachedSoftness) * 10f) / 10f;

        return new ReverbSettings(
            tier.Preset,
            reverb.Amount * _volume * damping,
            tier.DecayScale * (0.5f + (0.5f * damping)),
            tier.DelayScale);
    }

    private void ReportChurn()
    {
        if (_timing.RealTime < _nextChurnReport)
            return;

        if (_applyCalls > ChurnLimit)
            Log.Warning($"Room reverb churn: {_applyCalls} preset changes in the last {ChurnInterval.TotalSeconds} s");

        _applyCalls = 0;
        _nextChurnReport = _timing.RealTime + ChurnInterval;
    }

    private bool IsBetweenRooms()
    {
        if (_cachedZone.RoomSize > 0 || !_cachedZone.IsDoorway)
            return false;

        return IsOnValidGrid();
    }

    private bool IsOnValidGrid()
    {
        if (_player.LocalEntity is not { } player)
            return false;

        var xform = Transform(player);
        return xform.GridUid != null && HasComp<MapGridComponent>(xform.GridUid);
    }

    private void UpdateZoneCache()
    {
        if (_player.LocalEntity is not { } player)
        {
            _cachedZone = default;
            _lastGrid = null;
            return;
        }

        var xform = Transform(player);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
        {
            _cachedZone = default;
            _lastGrid = null;
            return;
        }

        var currentTile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var tileChanged = _lastGrid != gridUid || _lastTile != currentTile;

        if (!tileChanged && _timing.RealTime < _nextZoneScan)
            return;

        _lastGrid = gridUid;
        _lastTile = currentTile;
        _nextZoneScan = _timing.RealTime + ZoneScanInterval;

        var maxSearch = _proto.TryIndex(RoomReverbPrototype.Default, out var defaultProto)
            ? defaultProto.MaxSearchTiles
            : 220;

        _cachedZone = AnalyzeRoomZone(gridUid, grid, currentTile, maxSearch);
    }

    private void UpdateSoftnessCache()
    {
        if (_timing.RealTime < _nextSoftnessScan)
            return;

        _nextSoftnessScan = _timing.RealTime + SoftnessInterval;

        if (_player.LocalEntity is not { } player)
        {
            _cachedSoftness = 0f;
            return;
        }

        var xform = Transform(player);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
        {
            _cachedSoftness = 0f;
            return;
        }

        var center = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        _cachedSoftness = CalculateSoftness(gridUid, grid, xform.Coordinates, center);
    }
    private void AccumulateTileKind(int typeId, ref int techTiles, ref int sterileTiles, ref int softTiles)
    {
        switch (GetTileAcousticKind(typeId))
        {
            case TileAcousticKind.Technical:
                techTiles++;
                break;
            case TileAcousticKind.Sterile:
                sterileTiles++;
                break;
            case TileAcousticKind.Soft:
                softTiles++;
                break;
        }
    }

    private RoomZoneSnapshot AnalyzeRoomZone(EntityUid gridUid, MapGridComponent grid, Vector2i startTile, int maxTiles)
    {
        if (!_maps.TryGetTileRef(gridUid, grid, startTile, out var startRef) || startRef.Tile.IsEmpty)
            return default;

        if (IsDoorwayTile(gridUid, grid, startTile))
            return new RoomZoneSnapshot(0, RoomReverbPrototype.Default, 0f, IsDoorway: true, BeaconLabel: null);

        if (IsWallTile(gridUid, grid, startTile))
            return default;

        _visitedTiles.Clear();
        _bfsQueue.Clear();

        _visitedTiles.Add(startTile);
        _bfsQueue.Enqueue(startTile);

        var techTiles = 0;
        var sterileTiles = 0;
        var softTiles = 0;
        var vacuumEdges = 0;
        var closedEdges = 0;
        var beaconLabel = FindBeaconLabelOnTile(gridUid, grid, startTile);

        AccumulateTileKind(startRef.Tile.TypeId, ref techTiles, ref sterileTiles, ref softTiles);

        while (_bfsQueue.Count > 0 && _visitedTiles.Count < maxTiles)
        {
            var current = _bfsQueue.Dequeue();

            foreach (var dir in CardinalDirs)
            {
                if (_visitedTiles.Count >= maxTiles)
                    break;

                var next = current + dir;
                if (_visitedTiles.Contains(next))
                    continue;

                if (IsRoomBoundary(gridUid, grid, next))
                {
                    closedEdges++;
                    continue;
                }

                if (!_maps.TryGetTileRef(gridUid, grid, next, out var tileRef) || tileRef.Tile.IsEmpty)
                {
                    vacuumEdges++;
                    continue;
                }

                _visitedTiles.Add(next);
                beaconLabel ??= FindBeaconLabelOnTile(gridUid, grid, next);
                AccumulateTileKind(tileRef.Tile.TypeId, ref techTiles, ref sterileTiles, ref softTiles);
                _bfsQueue.Enqueue(next);
            }
        }

        while (_bfsQueue.Count > 0)
        {
            var current = _bfsQueue.Dequeue();

            foreach (var dir in CardinalDirs)
            {
                var next = current + dir;
                if (_visitedTiles.Contains(next))
                    continue;

                if (IsRoomBoundary(gridUid, grid, next))
                {
                    closedEdges++;
                    continue;
                }

                if (!_maps.TryGetTileRef(gridUid, grid, next, out var tileRef) || tileRef.Tile.IsEmpty)
                    vacuumEdges++;
            }
        }

        var roomSize = _visitedTiles.Count;
        var totalEdges = vacuumEdges + closedEdges;
        var vacuumExposure = totalEdges > 0 ? vacuumEdges / (float)totalEdges : 0f;
        var zoneId = ResolveZonePrototype(beaconLabel, roomSize, techTiles, sterileTiles, softTiles);

        return new RoomZoneSnapshot(roomSize, zoneId, vacuumExposure, IsDoorway: false, BeaconLabel: beaconLabel);
    }
    private string? FindBeaconLabelOnTile(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (!_beaconQuery.TryComp(ent, out var beacon) || !beacon.Enabled)
                continue;

            if (!string.IsNullOrWhiteSpace(beacon.Text))
                return beacon.Text;

            if (beacon.DefaultText != null)
                return Loc.GetString(beacon.DefaultText.Value);

            var name = MetaData(ent).EntityName;
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }

        return null;
    }

    private ProtoId<RoomReverbPrototype> ResolveZonePrototype(
        string? beaconLabel,
        int roomSize,
        int techTiles,
        int sterileTiles,
        int softTiles)
    {
        if (!string.IsNullOrWhiteSpace(beaconLabel))
        {
            if (ContainsAny(beaconLabel, "Chapel", "Church", "Court", "Bridge", "Library", "Церков", "Храм", "Суд", "Мостик", "Библиотек"))
                return RoomReverbPrototype.Hall;

            if (ContainsAny(beaconLabel, "Engi", "Atmos", "Tech", "Cargo", "Mining", "Salvage", "Shuttle", "Arrivals", "Evac", "Инженер", "Атмос", "Тех", "Карго", "Шахт", "Утил", "Шаттл", "Прибыт", "Эвак"))
                return RoomReverbPrototype.Technical;

            if (ContainsAny(beaconLabel, "Med", "Chem", "Viro", "Genet", "Sci", "Lab", "Kitchen", "Hydro", "Мед", "Хим", "Виро", "Генет", "Науч", "Лаб", "Кухн", "Гидро"))
                return RoomReverbPrototype.Sterile;

            if (ContainsAny(beaconLabel, "Dorm", "Bar", "Crew", "Cap", "HoP", "HoS", "CMO", "CE", "RD", "QM", "Дорм", "Кают", "Бар", "Жилой"))
                return RoomReverbPrototype.Soft;
        }

        if (roomSize <= 0)
            return RoomReverbPrototype.Default;

        var threshold = roomSize * 0.4f;

        if (softTiles >= threshold && softTiles >= techTiles && softTiles >= sterileTiles)
            return RoomReverbPrototype.Soft;

        if (sterileTiles >= threshold && sterileTiles >= techTiles)
            return RoomReverbPrototype.Sterile;

        if (techTiles >= threshold)
            return RoomReverbPrototype.Technical;

        return RoomReverbPrototype.Default;
    }

    private static bool ContainsAny(string text, params string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool IsDoorwayTile(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (_doorQuery.HasComp(ent) || _airlockQuery.HasComp(ent))
                return true;
        }

        return false;
    }

    private bool IsWallTile(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (_physicsQuery.TryComp(ent, out var physics) &&
                physics.CanCollide &&
                (physics.CollisionLayer & (int)CollisionGroup.Impassable) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsRoomBoundary(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (_doorQuery.HasComp(ent) || _airlockQuery.HasComp(ent))
                return true;

            if (_physicsQuery.TryComp(ent, out var physics) &&
                physics.CanCollide &&
                (physics.CollisionLayer & (int)CollisionGroup.Impassable) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private float CalculateSoftness(EntityUid gridUid, MapGridComponent grid, EntityCoordinates coords, Vector2i center)
    {
        var soft = 0;
        var total = 0;

        for (var x = -SoftRadius; x <= SoftRadius; x++)
        {
            for (var y = -SoftRadius; y <= SoftRadius; y++)
            {
                if (!_maps.TryGetTileRef(gridUid, grid, center + new Vector2i(x, y), out var tile) || tile.Tile.IsEmpty)
                    continue;

                total++;
                if (GetTileAcousticKind(tile.Tile.TypeId) == TileAcousticKind.Soft)
                    soft++;
            }
        }

        _seats.Clear();
        _lookup.GetEntitiesInRange(coords, SoftRadius, _seats);
        _tables.Clear();
        _lookup.GetEntitiesInRange(coords, SoftRadius, _tables);

        var softness = (total > 0 ? soft / (float)total : 0f)
            + (_seats.Count * SeatSoftness)
            + (_tables.Count * TableSoftness);

        return Math.Clamp(softness, 0f, MaxSoftness);
    }

    private TileAcousticKind GetTileAcousticKind(int typeId)
    {
        if (_tileKinds.TryGetValue(typeId, out var cached))
            return cached;

        var kind = TileAcousticKind.Standard;

        if (_tileDefs[typeId] is ContentTileDefinition def)
        {
            var id = def.ID;
            var collectionId = (def.FootstepSounds as SoundCollectionSpecifier)?.Collection.ToString();

            if (collectionId is "FootstepCarpet" or "FootstepGrass" ||
                id.Contains("Carpet", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("Wood", StringComparison.OrdinalIgnoreCase))
            {
                kind = TileAcousticKind.Soft;
            }
            else if (id.Contains("White", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Sterile", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Hospital", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Kitchen", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Freezer", StringComparison.OrdinalIgnoreCase))
            {
                kind = TileAcousticKind.Sterile;
            }
            else if (collectionId is "FootstepHull" or "FootstepCatwalk" ||
                     id.Contains("Plating", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Tech", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Catwalk", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("Lattice", StringComparison.OrdinalIgnoreCase))
            {
                kind = TileAcousticKind.Technical;
            }
        }

        _tileKinds[typeId] = kind;
        return kind;
    }
    private void RebuildDryFiles()
    {
        _dryFiles.Clear();

        foreach (var speech in _proto.EnumeratePrototypes<SpeechSoundsPrototype>())
        {
            AddDrySound(speech.SaySound);
            AddDrySound(speech.AskSound);
            AddDrySound(speech.ExclaimSound);
        }
    }

    private void AddDrySound(SoundSpecifier sound)
    {
        switch (sound)
        {
            case SoundPathSpecifier path:
                _dryFiles.Add(path.Path.ToString());
                break;

            case SoundCollectionSpecifier { Collection: { } collection }
                when _proto.TryIndex<SoundCollectionPrototype>(collection, out var proto):
                foreach (var file in proto.PickFiles)
                {
                    _dryFiles.Add(file.ToString());
                }
                break;
        }
    }

    private bool TryEnsureSlot()
    {
        if (_efxUnsupported)
            return false;

        if (Exists(_auxiliary) && Exists(_effect))
            return true;

        DeleteSlot(_auxiliary, _effect);

        EntityUid? effectUid = null;
        EntityUid? auxUid = null;

        try
        {
            var effect = _audio.CreateEffect();
            effectUid = effect.Entity;

            var auxiliary = _audio.CreateAuxiliary();
            auxUid = auxiliary.Entity;

            _effect = effectUid;
            _auxiliary = auxUid;
            _current = null;
            return true;
        }
        catch (Exception e)
        {
            Log.Warning($"OpenAL EFX не поддерживается текущим аудиоустройством, объёмная реверберация отключена: {e.Message}");
            DeleteSlot(auxUid, effectUid);
            _auxiliary = null;
            _effect = null;
            _efxUnsupported = true;
            return false;
        }
    }

    private bool ApplyReverb(ReverbSettings settings)
    {
        if (string.IsNullOrEmpty(settings.Preset) ||
            !_proto.TryIndex<AudioPresetPrototype>(settings.Preset, out var preset) ||
            !TryComp(_effect, out AudioEffectComponent? effect) ||
            !TryComp(_auxiliary, out AudioAuxiliaryComponent? auxiliary))
            return false;

        _audio.SetEffectPreset(_effect.Value, effect, ScalePreset(preset, settings));
        _audio.SetEffect(_auxiliary.Value, auxiliary, _effect.Value);
        _current = settings;
        _applyCalls++;
        return true;
    }


    private void AttachActiveSources()
    {
        if (!TryComp(_auxiliary, out AudioAuxiliaryComponent? slot))
            return;

        var attached = 0;
        var query = AllEntityQuery<AudioComponent>();
        while (query.MoveNext(out var audio))
        {
            if (audio.Global || audio.Auxiliary != null || _dryFiles.Contains(audio.FileName))
                continue;

            // Назначаем слот напрямую в OpenAL-источник, не трогая сетевое поле AudioComponent.Auxiliary:
            // это предотвращает перезапуск звука движком и оставляет AudioComponent.Auxiliary == null для очистки в DetachSources().
            ((IAudioSource)audio).SetAuxiliary(slot.Auxiliary);
            attached++;
        }

        AttachedSources = attached;
    }

    private void Clear(bool deleteSlot = false)
    {
        if (_current != null || AttachedSources > 0)
        {
            DetachSources();
            _current = null;
            AttachedSources = 0;
        }

        if (!deleteSlot || (_auxiliary == null && _effect == null))
            return;

        DeleteSlot(_auxiliary, _effect);
        _auxiliary = null;
        _effect = null;
    }

    private void DetachSources()
    {
        var query = AllEntityQuery<AudioComponent>();
        while (query.MoveNext(out var audio))
        {
            // Очищаем только локально привязанные источники, не затрагивая сущности с собственным AudioComponent.Auxiliary.
            if (audio.Auxiliary == null)
                ((IAudioSource)audio).SetAuxiliary(null);
        }
    }

    private void DeleteSlot(EntityUid? auxiliary, EntityUid? effect)
    {
        if (Exists(auxiliary))
            Del(auxiliary.Value);

        if (Exists(effect))
            Del(effect.Value);
    }

    private static ReverbProperties ScalePreset(AudioPresetPrototype preset, ReverbSettings settings) => new()
    {
        Density = preset.Density,
        Diffusion = MathF.Max(preset.Diffusion, MinDiffusion),
        Gain = Math.Clamp(preset.Gain * settings.Amount, 0f, 1f),
        GainHF = preset.GainHF,
        GainLF = preset.GainLF,
        DecayTime = Math.Clamp(preset.DecayTime * settings.DecayScale, 0.1f, 20f),
        DecayHFRatio = preset.DecayHFRatio,
        DecayLFRatio = preset.DecayLFRatio,
        ReflectionsGain = MathF.Min(preset.ReflectionsGain, MaxReflectionGain),
        ReflectionsDelay = Math.Clamp(preset.ReflectionsDelay * settings.DelayScale, 0f, 0.3f),
        ReflectionsPan = preset.ReflectionsPan,
        LateReverbGain = MathF.Min(preset.LateReverbGain, MaxReflectionGain),
        LateReverbDelay = Math.Clamp(preset.LateReverbDelay * settings.DelayScale, 0f, 0.1f),
        LateReverbPan = preset.LateReverbPan,
        EchoTime = preset.EchoTime,
        EchoDepth = 0f,
        ModulationTime = preset.ModulationTime,
        ModulationDepth = preset.ModulationDepth,
        AirAbsorptionGainHF = preset.AirAbsorptionGainHF,
        HFReference = preset.HFReference,
        LFReference = preset.LFReference,
        RoomRolloffFactor = preset.RoomRolloffFactor,
        DecayHFLimit = preset.DecayHFLimit,
    };

    private enum TileAcousticKind : byte
    {
        Standard,
        Technical,
        Sterile,
        Soft,
    }

    private readonly record struct RoomZoneSnapshot(
        int RoomSize,
        ProtoId<RoomReverbPrototype> ReverbId,
        float VacuumExposure,
        bool IsDoorway,
        string? BeaconLabel);
}

/// <summary>
/// Итоговые расчётные параметры реверберации для применения к аудиослоту OpenAL EFX.
/// </summary>
public record struct ReverbSettings(
    string Preset,
    float Amount,
    float DecayScale,
    float DelayScale);


