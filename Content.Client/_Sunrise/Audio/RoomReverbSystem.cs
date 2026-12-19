using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.CCVar;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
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
/// Клиентская система динамической реверберации, изменяющая звучание в зависимости от размера помещения, обстановки и близости к стенам.
/// </summary>
public sealed partial class RoomReverbSystem : EntitySystem
{
    // Основная клиентская логика расчёта геометрии помещений, обстановки и управления эффектами OpenAL EFX.
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityQuery<AirlockComponent> _airlockQuery = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;


    private const float MinDiffusion = 0.9f;
    private const float MaxReflectionGain = 1f;
    private const int SoftRadius = 4;
    private const int WallScanRadius = 3;
    private const float SeatSoftness = 0.04f;
    private const float TableSoftness = 0.02f;
    private const float MaxSoftness = 0.6f;

    private static readonly TimeSpan DoorwayHold = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan EnvironmentInterval = TimeSpan.FromSeconds(0.45);
    private static readonly Vector2i[] CardinalDirs =
    [
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    ];

    private TimeSpan _lastInRoom;
    private TimeSpan _nextEnvironmentCheck;
    private int _cachedRoomSize;
    private bool _efxUnsupported;
    private float _cachedSoftness;
    private float _cachedWallProximity;
    private EntityUid? _lastGrid;
    private Vector2i _lastTile;

    private readonly Dictionary<int, bool> _softTiles = [];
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
    /// Принудительные настройки реверберации для отладки.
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

        if (!_cfg.IsCVarRegistered(SunriseCCVars.RoomReverbVolume.Name))
        {
            _cfg.RegisterCVar(
                SunriseCCVars.RoomReverbVolume.Name,
                SunriseCCVars.RoomReverbVolume.DefaultValue,
                SunriseCCVars.RoomReverbVolume.Flags);
        }

        Subs.CVar(_cfg, SunriseCCVars.RoomReverbVolume, value => _volume = value, true);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());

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

    [SubscribeLocalEvent]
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
                ? new ReverbSettings("Bathroom", 1.5f, 2.5f, 1.2f, 1.5f)
                : null;
            shell.WriteLine($"Forced reverb: {(Forced != null ? "ON (Bathroom)" : "OFF")}");
            return;
        }

        shell.WriteLine($"RoomSize={_cachedRoomSize}, Softness={_cachedSoftness:F2}, WallProx={_cachedWallProximity:F2}, Current={_current?.Preset ?? "NONE"}, Sources={AttachedSources}, Volume={_volume:F2}");
    }

    /// <summary>
    /// Вычисляет целевые параметры реверберации для текущего положения слушателя.
    /// </summary>
    /// <returns>Параметры реверберации или <see langword="null"/>, если эффект не требуется.</returns>
    public ReverbSettings? GetWanted(RoomReverbPrototype reverb)
    {
        if (!CanApplyReverb(reverb))
            return null;

        var tier = reverb.TierFor(_cachedRoomSize);
        var damping = MathF.Round((1f - _cachedSoftness) * 10f) / 10f;

        var wallReflectionBoost = 1f + (_cachedWallProximity * 0.45f);
        var wallDelayFactor = 1f - (_cachedWallProximity * 0.35f);

        return new ReverbSettings(
            tier.Preset,
            reverb.Amount * _volume * damping,
            tier.DecayScale * (0.5f + (0.5f * damping)),
            tier.DelayScale * wallDelayFactor,
            wallReflectionBoost);
    }
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_proto.TryIndex(RoomReverbPrototype.Default, out var reverbProto) || reverbProto.Tiers.Count == 0)
        {
            Clear();
            return;
        }

        UpdateEnvironmentCache(reverbProto);

        var wanted = Forced ?? GetWanted(reverbProto);

        if (wanted != null)
            _lastInRoom = _timing.RealTime;
        else if (_volume > 0f && _current != null && IsInDoorway() && _timing.RealTime < _lastInRoom + DoorwayHold)
            wanted = _current;

        if (wanted == null)
        {
            Clear();
            return;
        }

        if (!TryEnsureSlot())
            return;

        if (wanted != _current)
            ApplyReverb(wanted.Value);

        if (_current == null)
        {
            Clear();
            return;
        }

        AttachActiveSources();
    }

    private bool CanApplyReverb(RoomReverbPrototype reverb)
    {
        if (_volume <= 0f || _cachedRoomSize < reverb.MinRoomTiles)
            return false;

        if (_cachedSoftness >= reverb.MaxSoftnessCutoff)
            return false;

        return IsOnValidGrid();
    }

    private bool IsOnValidGrid()
    {
        if (_player.LocalEntity is not { } player)
            return false;

        var xform = Transform(player);
        return xform.GridUid != null && TryComp<MapGridComponent>(xform.GridUid, out _);
    }

    private void UpdateEnvironmentCache(RoomReverbPrototype reverb)
    {
        if (_player.LocalEntity is not { } player)
            return;

        var xform = Transform(player);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
        {
            _cachedRoomSize = 0;
            _cachedSoftness = 0f;
            _cachedWallProximity = 0f;
            _lastGrid = null;
            return;
        }

        var currentTile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var tileChanged = _lastGrid != gridUid || _lastTile != currentTile;

        if (!tileChanged && _timing.RealTime < _nextEnvironmentCheck)
            return;

        _lastGrid = gridUid;
        _lastTile = currentTile;
        _nextEnvironmentCheck = _timing.RealTime + EnvironmentInterval;

        _cachedRoomSize = CalculateRoomSize(gridUid, grid, currentTile, reverb.MaxSearchTiles);
        _cachedSoftness = CalculateSoftness(gridUid, grid, xform.Coordinates, currentTile);
        _cachedWallProximity = CalculateWallProximity(gridUid, grid, currentTile);
    }
    private int CalculateRoomSize(EntityUid gridUid, MapGridComponent grid, Vector2i startTile, int maxTiles)
    {
        if (!_maps.TryGetTileRef(gridUid, grid, startTile, out var startRef) || startRef.Tile.IsEmpty)
            return 0;

        if (IsTileBlocked(gridUid, grid, startTile))
            return 0;

        _visitedTiles.Clear();
        _bfsQueue.Clear();

        _visitedTiles.Add(startTile);
        _bfsQueue.Enqueue(startTile);

        while (_bfsQueue.Count > 0 && _visitedTiles.Count < maxTiles)
        {
            var current = _bfsQueue.Dequeue();

            foreach (var dir in CardinalDirs)
            {
                var next = current + dir;
                if (_visitedTiles.Contains(next))
                    continue;

                if (IsTileBlocked(gridUid, grid, next))
                    continue;

                if (!_maps.TryGetTileRef(gridUid, grid, next, out var tileRef) || tileRef.Tile.IsEmpty)
                    return 0;

                _visitedTiles.Add(next);
                _bfsQueue.Enqueue(next);
            }
        }

        return _visitedTiles.Count;
    }

    private float CalculateWallProximity(EntityUid gridUid, MapGridComponent grid, Vector2i center)
    {
        var nearestDist = WallScanRadius + 1;

        for (var x = -WallScanRadius; x <= WallScanRadius; x++)
        {
            for (var y = -WallScanRadius; y <= WallScanRadius; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                var dist = Math.Max(Math.Abs(x), Math.Abs(y));
                if (dist >= nearestDist)
                    continue;

                var checkTile = center + new Vector2i(x, y);
                if (IsTileBlocked(gridUid, grid, checkTile))
                    nearestDist = dist;
            }
        }

        if (nearestDist > WallScanRadius)
            return 0f;

        return Math.Clamp(1f - ((nearestDist - 1f) / WallScanRadius), 0f, 1f);
    }

    private bool IsTileBlocked(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (_doorQuery.TryComp(ent, out var door))
            {
                if (door.State != DoorState.Open)
                    return true;

                continue;
            }

            if (_airlockQuery.HasComp(ent))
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

    private bool IsInDoorway()
    {
        if (_cachedRoomSize > 0)
            return false;

        return IsOnValidGrid();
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
                if (IsSoftTile(tile.Tile.TypeId))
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

    private bool IsSoftTile(int typeId)
    {
        if (_softTiles.TryGetValue(typeId, out var soft))
            return soft;

        soft = _tileDefs[typeId] is ContentTileDefinition { FootstepSounds: SoundCollectionSpecifier { Collection: { } collection } }
            && (collection == "FootstepCarpet" || collection == "FootstepGrass");
        _softTiles[typeId] = soft;
        return soft;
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

    private void ApplyReverb(ReverbSettings settings)
    {
        if (!_proto.TryIndex<AudioPresetPrototype>(settings.Preset, out var preset) ||
            !TryComp(_effect, out AudioEffectComponent? effect) ||
            !TryComp(_auxiliary, out AudioAuxiliaryComponent? auxiliary))
            return;

        _audio.SetEffectPreset(_effect.Value, effect, ScalePreset(preset, settings));
        _audio.SetEffect(_auxiliary.Value, auxiliary, _effect.Value);
        _current = settings;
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
        ReflectionsGain = MathF.Min(preset.ReflectionsGain * settings.WallReflectionBoost, MaxReflectionGain),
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
}

/// <summary>
/// Итоговые расчётные параметры реверберации для применения к аудиослоту OpenAL EFX.
/// </summary>
public record struct ReverbSettings(
    string Preset,
    float Amount,
    float DecayScale,
    float DelayScale,
    float WallReflectionBoost);
