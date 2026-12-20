using System.Linq;
using System.Numerics;
using Content.Shared.Audio;
using Content.Shared.Doors.Components;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Клиентская система расчёта акустической окклюзии, учитывающая тип препятствий
/// (стены, двери, окна, решётки), открытый космос, вибрации корпуса и критическое состояние.
/// </summary>
public sealed partial class AudioOcclusionSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private const float SilentOcclusion = 50f;
    private const float StructureOcclusion = 6f;
    private const float StructureOcclusionPerTile = 2.5f;
    private const float AmbienceStructureOcclusion = 6f;
    private const float OwnVacuumOcclusion = 8.5f;
    private const float HelmetOcclusion = 2.5f;
    private const float AmbienceHelmetOcclusion = 4.5f;
    private const float CritOcclusion = 14f;
    private const float CritFadeSpeed = 1.5f;
    private const float AirAbsorptionPerTile = 0.07f;
    private const float VacuumWallFactor = 0.5f;
    private const float WallWeight = 2.5f;
    private const float DoorWeight = 1.8f;
    private const float WindowWeight = 1.5f;
    private const float FlimsyWeight = 0.25f;

    private const int OcclusionMask = (int)(CollisionGroup.Impassable | CollisionGroup.InteractImpassable);
    private const float ContactRange = 1.5f;
    private const float SourceMatchRange = 0.05f;
    private const float SourceClearance = 0.75f;
    private const float OwnBodyRange = 0.3f;
    private const int OwnSearchDepth = 4;

    private EntityQuery<OccluderComponent> _occluderQuery;
    private EntityQuery<DoorComponent> _doorQuery;

    private float _maxRayLength;
    private List<SourceInfo> _sources = [];
    private List<SourceInfo> _sourcesNext = [];
    private HashSet<EntityUid> _ambientParents = [];
    private HashSet<EntityUid> _ambientParentsNext = [];
    private HashSet<EntityUid> _ownParents = [];
    private HashSet<EntityUid> _ownParentsNext = [];

    private EntityUid? _wornHelmet;
    private EntityUid? _listenerGrid;
    private EntityUid? _lastLocalEntity;
    private bool _listenerGrounded;
    private bool _listenerInVacuum;
    private float _critFactor;

    /// <summary>
    /// Текущий коэффициент заглушения звука в вакууме для локального слушателя.
    /// </summary>
    public float ListenerVacuumFactor { get; private set; }

    /// <summary>
    /// Текущее значение окклюзии для фонового эмбиента.
    /// </summary>
    public float AmbienceOcclusionValue { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        UpdatesOutsidePrediction = true;
        UpdatesBefore.Add(typeof(AudioSystem));

        _occluderQuery = GetEntityQuery<OccluderComponent>();
        _doorQuery = GetEntityQuery<DoorComponent>();

        Subs.CVar(_cfg, CVars.AudioRaycastLength, value => _maxRayLength = value, true);
        _audio.GetOcclusionOverride += GetOcclusion;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _audio.GetOcclusionOverride -= GetOcclusion;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var local = _player.LocalEntity;
        if (local != _lastLocalEntity)
        {
            _lastLocalEntity = local;
            _critFactor = 0f;
        }

        var isCritical = false;

        if (local != null)
        {
            var localXform = Transform(local.Value);
            var worldPos = _xform.GetWorldPosition(localXform);
            _listenerInVacuum = IsOpenSpace(localXform.MapID, worldPos, out _listenerGrid);
            _listenerGrounded = _listenerGrid != null && !_gravity.IsWeightless(local.Value);
            isCritical = _mobState.IsCritical(local.Value);

            _wornHelmet = _listenerInVacuum && _inventory.TryGetSlotEntity(local.Value, "head", out var head)
                ? head
                : null;
        }
        else
        {
            _listenerInVacuum = false;
            _listenerGrid = null;
            _listenerGrounded = false;
            _wornHelmet = null;
        }

        var targetCrit = isCritical ? 1f : 0f;
        _critFactor = targetCrit > _critFactor
            ? MathF.Min(_critFactor + (frameTime * CritFadeSpeed), 1f)
            : MathF.Max(_critFactor - (frameTime * CritFadeSpeed), 0f);

        ListenerVacuumFactor = _listenerInVacuum ? 1f : 0f;

        var ambienceVacuum = _listenerGrounded ? StructureOcclusion + AmbienceStructureOcclusion : SilentOcclusion;
        AmbienceOcclusionValue = (_wornHelmet != null ? AmbienceHelmetOcclusion : 0f)
            + (ambienceVacuum * ListenerVacuumFactor)
            + (CritOcclusion * _critFactor);

        _sourcesNext.Clear();
        _ambientParentsNext.Clear();
        _ownParentsNext.Clear();

        var query = AllEntityQuery<AudioComponent, TransformComponent>();
        while (query.MoveNext(out _, out var audio, out var xform))
        {
            if (audio.Global ||
                xform.MapID == MapId.Nullspace ||
                (audio.Flags & AudioFlags.NoOcclusion) != 0)
            {
                continue;
            }

            if (HasComp<AmbientSoundComponent>(xform.ParentUid))
                _ambientParentsNext.Add(xform.ParentUid);

            if (local != null && IsOwnedBy(xform.ParentUid, local.Value))
                _ownParentsNext.Add(xform.ParentUid);

            var position = (audio.Flags & AudioFlags.GridAudio) != 0
                ? _maps.GetGridPosition(xform.ParentUid)
                : _xform.GetWorldPosition(xform);

            var open = IsOpenSpace(xform.MapID, position, out var grid);
            _sourcesNext.Add(new SourceInfo(new MapCoordinates(position, xform.MapID), open, grid));
        }

        (_sources, _sourcesNext) = (_sourcesNext, _sources);
        (_ambientParents, _ambientParentsNext) = (_ambientParentsNext, _ambientParents);
        (_ownParents, _ownParentsNext) = (_ownParentsNext, _ownParents);
    }

    private float GetOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEnt)
    {
        var sourcePos = listener.Position + delta;
        var source = FindSource(listener.MapId, sourcePos);
        if (source == null)
        {
            var open = IsOpenSpace(listener.MapId, sourcePos, out var grid);
            source = new SourceInfo(new MapCoordinates(sourcePos, listener.MapId), open, grid);
        }

        var own = distance < OwnBodyRange || (ignoredEnt is { } parent && _ownParents.Contains(parent));
        var vacuum = MathF.Max(ListenerVacuumFactor, source.Value.OpenSpace ? 1f : 0f);

        var walls = 0f;
        if (!own)
        {
            walls = GetWallOcclusion(listener, delta, distance, ignoredEnt)
                * (1f - (vacuum * (1f - VacuumWallFactor)));
        }

        float vacuumOcclusion;
        if (own)
            vacuumOcclusion = OwnVacuumOcclusion;
        else if (CarriesThroughStructure(source))
            vacuumOcclusion = StructureOcclusion + (StructureOcclusionPerTile * distance);
        else
            vacuumOcclusion = SilentOcclusion;

        var helmet = _wornHelmet != null ? HelmetOcclusion : 0f;
        if (own)
        {
            if (ignoredEnt != null && ignoredEnt == _wornHelmet)
                helmet = 0f;
        }
        else if (helmet > 0f && ignoredEnt is { } ambient && _ambientParents.Contains(ambient))
        {
            helmet = AmbienceHelmetOcclusion;
        }

        var air = distance * AirAbsorptionPerTile * (1f - vacuum);
        var crit = own ? 0f : CritOcclusion * _critFactor;

        return walls + helmet + air + (vacuumOcclusion * vacuum) + crit;
    }

    private bool CarriesThroughStructure(SourceInfo? source)
    {
        return _listenerGrounded
            && source is { OpenSpace: false, Grid: { } grid }
            && grid == _listenerGrid;
    }

    private float GetWallOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEnt)
    {
        var rayLength = MathF.Min(distance - SourceClearance, _maxRayLength);
        if (rayLength <= 0f)
            return 0f;

        var ray = new CollisionRay(listener.Position, delta / distance, OcclusionMask);

        var hits = _physics.IntersectRayWithPredicate(
                listener.MapId,
                ray,
                ignoredEnt,
                static (uid, ignored) => uid == ignored,
                rayLength,
                returnOnFirstHit: false)
            .ToList();

        var occlusion = 0f;
        for (var i = 0; i < hits.Count; i++)
        {
            var uid = hits[i].HitEntity;
            var seen = false;
            for (var j = 0; j < i && !seen; j++)
            {
                seen = hits[j].HitEntity == uid;
            }

            if (!seen)
                occlusion += ObstacleWeight(uid);
        }

        return occlusion;
    }

    private float ObstacleWeight(EntityUid uid)
    {
        if (_occluderQuery.TryComp(uid, out var occluder) && occluder.Enabled)
            return WallWeight;

        if (_doorQuery.HasComp(uid))
            return DoorWeight;

        if (_tag.HasTag(uid, WindowTag))
            return WindowWeight;

        return FlimsyWeight;
    }

    private bool IsOwnedBy(EntityUid uid, EntityUid owner)
    {
        for (var i = 0; i < OwnSearchDepth && uid.IsValid(); i++)
        {
            if (uid == owner)
                return true;

            uid = Transform(uid).ParentUid;
        }

        return false;
    }

    private SourceInfo? FindSource(MapId map, Vector2 position)
    {
        foreach (var source in _sources)
        {
            if (source.Position.MapId == map &&
                (source.Position.Position - position).LengthSquared() <= SourceMatchRange * SourceMatchRange)
            {
                return source;
            }
        }

        return null;
    }

    private bool IsOpenSpace(MapId map, Vector2 position, out EntityUid? grid)
    {
        grid = null;

        if (!_maps.TryFindGridAt(map, position, out var gridUid, out var gridComp))
            return true;

        grid = gridUid;
        return !_maps.TryGetTileRef(gridUid, gridComp, _maps.WorldToTile(gridUid, gridComp, position), out var tile)
            || tile.Tile.IsEmpty;
    }

    private readonly record struct SourceInfo(MapCoordinates Position, bool OpenSpace, EntityUid? Grid);
}
