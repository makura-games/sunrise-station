using Content.Shared.Construction;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.RadialConstruction;

public sealed partial class RadialConstructionSystem
{
    [Dependency] private MetaDataSystem _metadata = default!;

    // Индекс содержит только результаты ограниченных рецептов и незавершённые постройки.
    private readonly Dictionary<EntityUid, QuotaEntry> _quotaEntries = new();
    private readonly Dictionary<MapId, HashSet<EntityUid>> _quotaByMap = new();
    private readonly HashSet<string> _quotaPrototypes = new();
    private readonly HashSet<string> _quotaConstructionIds = new();
    private readonly List<QuotaMenuEntry> _quotaMenus = new();
    private bool _quotaIndexInitialized;
    private bool _quotaMenusDirty;

    private void InitializeQuotaIndex()
    {
        if (!_net.IsServer)
            return;

        EntityManager.EntityInitialized += OnQuotaEntityInitialized;
        SubscribeLocalEvent<Robust.Shared.Prototypes.PrototypesReloadedEventArgs>(OnQuotaPrototypesReloaded);
        SubscribeLocalEvent<RadialConstructionQuotaTrackedComponent, EntityTerminatingEvent>(OnQuotaEntityTerminating);
        SubscribeLocalEvent<RadialConstructionQuotaTrackedComponent, MapUidChangedEvent>(OnQuotaMapChanged);
        SubscribeLocalEvent<RadialConstructionQuotaTrackedComponent, MetaFlagRemoveAttemptEvent>(OnQuotaFlagRemove);
        SubscribeLocalEvent<RadialConstructionInProgressComponent, ComponentShutdown>(OnProgressShutdown);
        SubscribeLocalEvent<RadialBuilderMaterialComponent, BoundUIOpenedEvent>(OnQuotaMenuOpened);
        SubscribeLocalEvent<RadialBuilderMaterialComponent, BoundUIClosedEvent>(OnQuotaMenuClosed);
    }

    public override void Shutdown()
    {
        if (_net.IsServer)
            EntityManager.EntityInitialized -= OnQuotaEntityInitialized;
        ClearQuotaIndex();
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer || _quotaMenus.Count == 0)
            return;

        var dirty = _quotaMenusDirty;
        _quotaMenusDirty = false;
        for (var i = _quotaMenus.Count - 1; i >= 0; i--)
        {
            var entry = _quotaMenus[i];
            if (TerminatingOrDeleted(entry.Owner) || TerminatingOrDeleted(entry.Actor) ||
                !_xformQuery.TryComp(entry.Actor, out var xform) ||
                !TryComp<RadialBuilderMaterialComponent>(entry.Owner, out var builder))
            {
                _quotaMenus.RemoveAt(i);
                continue;
            }

            if (!dirty && xform.MapID == entry.Map && xform.Coordinates.Equals(entry.Coords))
                continue;

            entry.Coords = xform.Coordinates;
            entry.Map = xform.MapID;
            UpdateUiState((entry.Owner, builder), entry.Actor);
        }
    }

    private void ClearQuotaIndex()
    {
        var flagged = new List<EntityUid>(_quotaEntries.Keys);
        _quotaEntries.Clear();
        _quotaByMap.Clear();
        _quotaPrototypes.Clear();
        _quotaConstructionIds.Clear();
        _quotaMenus.Clear();

        foreach (var uid in flagged)
        {
            if (!TerminatingOrDeleted(uid))
            {
                RemComp<RadialConstructionQuotaTrackedComponent>(uid);
                _metadata.RemoveFlag(uid, MetaDataFlags.ExtraTransformEvents);
            }
        }

        _quotaIndexInitialized = false;
        _quotaMenusDirty = false;
    }

    private string? ResolveResultPrototype(EntityUid user, RadialStructureRecipePrototype recipe)
    {
        if (recipe.MaxCountPerMap != null && recipe.ResultPrototype == null)
            return null;

        if (_proto.TryIndex(recipe.ResultConstruction, out var construction) &&
            _proto.TryIndex(construction.Graph, out var graph) &&
            graph.Nodes.TryGetValue(construction.TargetNode, out var node) && node.Entity != null)
        {
            var actual = node.Entity.GetId(null, user, new GraphNodeEntityArgs(EntityManager));
            return recipe.ResultPrototype == null || actual == recipe.ResultPrototype.Value.Id ? actual : null;
        }

        return null;
    }

    private void EnsureQuotaIndex()
    {
        if (_quotaIndexInitialized || !_net.IsServer)
            return;

        _quotaIndexInitialized = true;

        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.MaxCountPerMap == null)
                continue;

            _quotaConstructionIds.Add(recipe.ResultConstruction.Id);

            if (recipe.ResultPrototype is { } prototype)
                _quotaPrototypes.Add(prototype.Id);
        }

        // Единственный начальный обход: последующие изменения обслуживаются событиями жизненного цикла.
        var query = AllEntityQuery<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _))
            RefreshQuotaEntity(uid);
    }

    private void OnQuotaPrototypesReloaded(Robust.Shared.Prototypes.PrototypesReloadedEventArgs args)
    {
        var flagged = new List<EntityUid>(_quotaEntries.Keys);
        _quotaEntries.Clear();
        _quotaByMap.Clear();
        _quotaPrototypes.Clear();
        _quotaConstructionIds.Clear();
        _quotaIndexInitialized = false;

        foreach (var uid in flagged)
        {
            if (!TerminatingOrDeleted(uid))
            {
                RemComp<RadialConstructionQuotaTrackedComponent>(uid);
                _metadata.RemoveFlag(uid, MetaDataFlags.ExtraTransformEvents);
            }
        }

        _quotaMenusDirty = true;
    }

    private void OnQuotaEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (_net.IsServer && _quotaIndexInitialized)
            RefreshQuotaEntity(ent.Owner);
    }

    private void OnQuotaEntityTerminating(Entity<RadialConstructionQuotaTrackedComponent> ent, ref EntityTerminatingEvent args)
    {
        RemoveQuotaEntity(ent.Owner);
    }

    private void OnQuotaMapChanged(Entity<RadialConstructionQuotaTrackedComponent> ent, ref MapUidChangedEvent args)
    {
        RefreshQuotaEntity(ent.Owner);
    }

    private void OnQuotaFlagRemove(Entity<RadialConstructionQuotaTrackedComponent> ent, ref MetaFlagRemoveAttemptEvent args)
    {
        if (_quotaEntries.ContainsKey(ent.Owner))
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }

    private void OnProgressShutdown(Entity<RadialConstructionInProgressComponent> ent, ref ComponentShutdown args)
    {
        RefreshQuotaEntity(ent.Owner, ignoreProgress: true);
    }

    private void RefreshQuotaEntity(EntityUid uid, bool ignoreProgress = false)
    {
        if (!_net.IsServer || !_quotaIndexInitialized)
            return;

        if (TerminatingOrDeleted(uid) || !_xformQuery.TryComp(uid, out var xform))
        {
            RemoveQuotaEntity(uid);
            return;
        }

        var prototype = MetaData(uid).EntityPrototype?.ID;
        string? constructionId = null;
        if (!ignoreProgress && TryComp<RadialConstructionInProgressComponent>(uid, out var progress) &&
            _quotaConstructionIds.Contains(progress.ConstructionId))
            constructionId = progress.ConstructionId;

        if ((prototype == null || !_quotaPrototypes.Contains(prototype)) && constructionId == null)
        {
            RemoveQuotaEntity(uid);
            return;
        }

        if (_quotaEntries.TryGetValue(uid, out var oldEntry) && oldEntry.Map != xform.MapID &&
            _quotaByMap.TryGetValue(oldEntry.Map, out var oldEntries))
        {
            oldEntries.Remove(uid);

            if (oldEntries.Count == 0)
                _quotaByMap.Remove(oldEntry.Map);
        }

        _quotaEntries[uid] = new QuotaEntry(xform.MapID, prototype, constructionId);
        if (!_quotaByMap.TryGetValue(xform.MapID, out var entries))
            _quotaByMap[xform.MapID] = entries = new HashSet<EntityUid>();
        entries.Add(uid);
        EnsureComp<RadialConstructionQuotaTrackedComponent>(uid);
        _metadata.AddFlag(uid, MetaDataFlags.ExtraTransformEvents);
        _quotaMenusDirty = true;
    }

    private void RemoveQuotaEntity(EntityUid uid)
    {
        if (!_quotaEntries.Remove(uid, out var entry))
            return;

        if (_quotaByMap.TryGetValue(entry.Map, out var entries))
        {
            entries.Remove(uid);

            if (entries.Count == 0)
                _quotaByMap.Remove(entry.Map);
        }

        _quotaMenusDirty = true;
        if (!TerminatingOrDeleted(uid))
        {
            RemComp<RadialConstructionQuotaTrackedComponent>(uid);
            _metadata.RemoveFlag(uid, MetaDataFlags.ExtraTransformEvents);
        }
    }

    private void OnQuotaMenuOpened(Entity<RadialBuilderMaterialComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!_net.IsServer || !Equals(args.UiKey, RadialConstructionUiKey.Key))
            return;

        foreach (var existing in _quotaMenus)
        {
            if (existing.Owner == ent.Owner && existing.Actor == args.Actor)
            {
                _quotaMenusDirty = true;
                return;
            }
        }

        var coords = _xformQuery.TryComp(args.Actor, out var xform) ? xform.Coordinates : EntityCoordinates.Invalid;
        var map = xform?.MapID ?? MapId.Nullspace;
        _quotaMenus.Add(new QuotaMenuEntry(ent.Owner, args.Actor, coords, map));
        _quotaMenusDirty = true;
    }

    private void OnQuotaMenuClosed(Entity<RadialBuilderMaterialComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, RadialConstructionUiKey.Key))
            return;

        for (var i = _quotaMenus.Count - 1; i >= 0; i--)
        {
            if (_quotaMenus[i].Owner == ent.Owner && _quotaMenus[i].Actor == args.Actor)
            {
                _quotaMenus.RemoveAt(i);
                break;
            }
        }

        if (_ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(ent.Owner, args.UiKey, out var state))
        {
            var actorNet = GetNetEntity(args.Actor);
            var personal = new Dictionary<NetEntity, HashSet<Robust.Shared.Prototypes.ProtoId<RadialStructureRecipePrototype>>>(state.PersonalLimitReachedRecipes);
            var personalReasons = new Dictionary<NetEntity, Dictionary<Robust.Shared.Prototypes.ProtoId<RadialStructureRecipePrototype>, string>>(state.PersonalFailureReasons);
            if (personal.Remove(actorNet) | personalReasons.Remove(actorNet))
                _ui.SetUiState(ent.Owner, args.UiKey, new RadialConstructionBoundUserInterfaceState(state.LimitReachedRecipes, personal, personalReasons));
        }
    }

    private sealed class QuotaMenuEntry(EntityUid owner, EntityUid actor, EntityCoordinates coords, MapId map)
    {
        public readonly EntityUid Owner = owner;
        public readonly EntityUid Actor = actor;
        public EntityCoordinates Coords = coords;
        public MapId Map = map;
    }

    private readonly record struct QuotaEntry(MapId Map, string? Prototype, string? ConstructionId);
}
