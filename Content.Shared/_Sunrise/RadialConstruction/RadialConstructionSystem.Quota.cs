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
    private readonly HashSet<(EntityUid Owner, EntityUid Actor)> _quotaMenus = new();
    private bool _quotaIndexInitialized;
    private bool _quotaMenusDirty;

    private void InitializeQuotaIndex()
    {
        EntityManager.EntityInitialized += OnQuotaEntityInitialized;
        SubscribeLocalEvent<Robust.Shared.Prototypes.PrototypesReloadedEventArgs>(OnQuotaPrototypesReloaded);
        SubscribeLocalEvent<TransformComponent, EntityTerminatingEvent>(OnQuotaEntityTerminating);
        SubscribeLocalEvent<TransformComponent, MapUidChangedEvent>(OnQuotaMapChanged);
        SubscribeLocalEvent<TransformComponent, MetaFlagRemoveAttemptEvent>(OnQuotaFlagRemove);
        SubscribeLocalEvent<RadialConstructionInProgressComponent, ComponentShutdown>(OnProgressShutdown);
        SubscribeLocalEvent<RadialBuilderMaterialComponent, BoundUIOpenedEvent>(OnQuotaMenuOpened);
        SubscribeLocalEvent<RadialBuilderMaterialComponent, BoundUIClosedEvent>(OnQuotaMenuClosed);
    }

    public override void Shutdown()
    {
        EntityManager.EntityInitialized -= OnQuotaEntityInitialized;
        ClearQuotaIndex();
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer || !_quotaMenusDirty)
            return;

        _quotaMenusDirty = false;
        foreach (var (owner, actor) in _quotaMenus)
        {
            if (!TerminatingOrDeleted(owner) && !TerminatingOrDeleted(actor) &&
                TryComp<RadialBuilderMaterialComponent>(owner, out var builder))
                UpdateUiState((owner, builder), actor);
        }
    }

    private void ClearQuotaIndex()
    {
        _quotaEntries.Clear();
        _quotaByMap.Clear();
        _quotaPrototypes.Clear();
        _quotaConstructionIds.Clear();
        _quotaMenus.Clear();
        _quotaIndexInitialized = false;
        _quotaMenusDirty = false;
    }

    private string? ResolveResultPrototype(EntityUid user, RadialStructureRecipePrototype recipe)
    {
        if (recipe.ResultPrototype is { } result)
            return result.Id;

        if (_proto.TryIndex(recipe.ResultConstruction, out var construction) &&
            _proto.TryIndex(construction.Graph, out var graph) &&
            graph.Nodes.TryGetValue(construction.TargetNode, out var node) && node.Entity != null)
            return node.Entity.GetId(null, user, new GraphNodeEntityArgs(EntityManager));

        return null;
    }

    private void EnsureQuotaIndex(EntityUid user)
    {
        if (_quotaIndexInitialized || !_net.IsServer)
            return;

        _quotaIndexInitialized = true;
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.MaxCountPerMap == null)
                continue;
            _quotaConstructionIds.Add(recipe.ResultConstruction.Id);
            if (ResolveResultPrototype(user, recipe) is { } prototype)
                _quotaPrototypes.Add(prototype);
        }

        // Единственный начальный обход: последующие изменения обслуживаются событиями жизненного цикла.
        var query = AllEntityQuery<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _))
            RefreshQuotaEntity(uid);
    }

    private void OnQuotaPrototypesReloaded(Robust.Shared.Prototypes.PrototypesReloadedEventArgs args)
    {
        _quotaEntries.Clear();
        _quotaByMap.Clear();
        _quotaPrototypes.Clear();
        _quotaConstructionIds.Clear();
        _quotaIndexInitialized = false;
        _quotaMenusDirty = true;
    }

    private void OnQuotaEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (_net.IsServer && _quotaIndexInitialized)
            RefreshQuotaEntity(ent.Owner);
    }

    private void OnQuotaEntityTerminating(Entity<TransformComponent> ent, ref EntityTerminatingEvent args)
    {
        RemoveQuotaEntity(ent.Owner);
    }

    private void OnQuotaMapChanged(Entity<TransformComponent> ent, ref MapUidChangedEvent args)
    {
        if (!_net.IsServer)
            return;

        if (_quotaEntries.ContainsKey(ent.Owner))
            RefreshQuotaEntity(ent.Owner);

        // Пользователь мог перейти на другую карту при открытом меню.
        if (_quotaMenus.Count > 0)
            _quotaMenusDirty = true;
    }

    private void OnQuotaFlagRemove(Entity<TransformComponent> ent, ref MetaFlagRemoveAttemptEvent args)
    {
        if (_quotaEntries.ContainsKey(ent.Owner))
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
        foreach (var (_, actor) in _quotaMenus)
        {
            if (actor == ent.Owner)
            {
                args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
                break;
            }
        }
    }

    private void OnProgressShutdown(Entity<RadialConstructionInProgressComponent> ent, ref ComponentShutdown args)
    {
        RefreshQuotaEntity(ent.Owner, ignoreProgress: true);
    }

    private void RefreshQuotaEntity(EntityUid uid, bool ignoreProgress = false)
    {
        if (!_net.IsServer || !_quotaIndexInitialized)
            return;

        RemoveQuotaEntity(uid);
        if (TerminatingOrDeleted(uid) || !_xformQuery.TryComp(uid, out var xform))
            return;

        var prototype = MetaData(uid).EntityPrototype?.ID;
        string? constructionId = null;
        if (!ignoreProgress && TryComp<RadialConstructionInProgressComponent>(uid, out var progress) &&
            _quotaConstructionIds.Contains(progress.ConstructionId))
            constructionId = progress.ConstructionId;

        if ((prototype == null || !_quotaPrototypes.Contains(prototype)) && constructionId == null)
            return;

        _quotaEntries[uid] = new QuotaEntry(xform.MapID, prototype, constructionId);
        if (!_quotaByMap.TryGetValue(xform.MapID, out var entries))
            _quotaByMap[xform.MapID] = entries = new HashSet<EntityUid>();
        entries.Add(uid);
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
    }

    private void OnQuotaMenuOpened(Entity<RadialBuilderMaterialComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!_net.IsServer || !Equals(args.UiKey, RadialConstructionUiKey.Key))
            return;

        _quotaMenus.Add((ent.Owner, args.Actor));
        _metadata.AddFlag(args.Actor, MetaDataFlags.ExtraTransformEvents);
        _quotaMenusDirty = true;
    }

    private void OnQuotaMenuClosed(Entity<RadialBuilderMaterialComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, RadialConstructionUiKey.Key))
            _quotaMenus.Remove((ent.Owner, args.Actor));
    }

    private readonly record struct QuotaEntry(MapId Map, string? Prototype, string? ConstructionId);
}
