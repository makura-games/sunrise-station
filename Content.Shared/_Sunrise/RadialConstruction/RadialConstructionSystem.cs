using Content.Shared.Construction.Prototypes;
using Robust.Shared.Map;
using Content.Shared.GameTicking;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.RadialConstruction;

public sealed partial class RadialConstructionSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    private readonly HashSet<ConstructionReservation> _reservations = new();
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadialBuilderMaterialComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _reservations.Clear());
    }

    private void OnUseInHand(Entity<RadialBuilderMaterialComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryOpenMenu(ent.AsNullable(), args.User);
    }

    private void UpdateUiState(Entity<RadialBuilderMaterialComponent> ent, EntityUid user)
    {
        var limitReached = new HashSet<ProtoId<RadialStructureRecipePrototype>>();
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.Category != ent.Comp.Category || recipe.MaxCountPerMap == null)
                continue;

            if (!CanConstruct(user, recipe, quiet: true))
                limitReached.Add(recipe.ID);
        }

        SetPersonalLimitReachedRecipes(ent.Owner, user, limitReached);
    }

    /// <summary>
    /// Обновляет список достигнутых лимитов одного пользователя без замены списков остальных.
    /// </summary>
    public void SetPersonalLimitReachedRecipes(
        EntityUid owner,
        EntityUid actor,
        HashSet<ProtoId<RadialStructureRecipePrototype>> limitReachedRecipes)
    {
        _ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(owner, RadialConstructionUiKey.Key, out var state);
        var personalLimits = state == null
            ? new Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>()
            : new Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>(state.PersonalLimitReachedRecipes);
        personalLimits[GetNetEntity(actor)] = new HashSet<ProtoId<RadialStructureRecipePrototype>>(limitReachedRecipes);
        _ui.SetUiState(owner, RadialConstructionUiKey.Key,
            new RadialConstructionBoundUserInterfaceState(
                state?.LimitReachedRecipes ?? new HashSet<ProtoId<RadialStructureRecipePrototype>>(), personalLimits));
    }

    public bool TryOpenMenu(Entity<RadialBuilderMaterialComponent?> ent, EntityUid user)
    {
        if (!CanOpenMenu(ent, user) || !Resolve(ent, ref ent.Comp, false))
            return false;

        if (_net.IsServer)
            UpdateUiState((ent.Owner, ent.Comp!), user);

        return _ui.TryToggleUi(ent.Owner, RadialConstructionUiKey.Key, user);
    }

    public bool CanOpenMenu(Entity<RadialBuilderMaterialComponent?> ent, EntityUid user, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent))
            return false;

        if (ent.Comp.Whitelist == null)
            return true;

        return _whitelist.IsValid(ent.Comp.Whitelist, user);
    }

    public bool CanConstructByConstructionId(EntityUid user, string constructionId, bool quiet = false)
    {
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.MaxCountPerMap == null || recipe.ResultConstruction.Id != constructionId)
                continue;

            if (!CanConstruct(user, recipe, quiet))
                return false;
        }

        return true;
    }

    public bool CanConstruct(EntityUid user, RadialStructureRecipePrototype recipe, bool quiet = false)
    {
        if (recipe.MaxCountPerMap == null)
            return true;

        if (!_xformQuery.TryGetComponent(user, out var userXform))
            return false;

        return CanConstructOnMap(user, recipe, userXform.MapID, quiet);
    }

    private bool CanConstructOnMap(EntityUid user, RadialStructureRecipePrototype recipe, MapId mapId, bool quiet, ConstructionReservation? ownReservation = null)
    {
        if (recipe.MaxCountPerMap == null)
            return true;

        var count = 0;
        foreach (var reservation in _reservations)
        {
            if (reservation != ownReservation && reservation.MapId == mapId && reservation.ConstructionId == recipe.ResultConstruction.Id)
                count++;
        }

        if (recipe.MaxCountPerMap <= count)
            return LimitReached();

        var targetProtoId = recipe.ResultPrototype?.Id;

        if (targetProtoId == null && _proto.TryIndex(recipe.ResultConstruction, out var construction))
        {
            if (_proto.TryIndex(construction.Graph, out var graph)
                && graph.Nodes.TryGetValue(construction.TargetNode, out var node)
                && node.Entity != null)
            {
                targetProtoId = node.Entity.GetId(null, user, new Content.Shared.Construction.GraphNodeEntityArgs(EntityManager));
            }
        }

        if (targetProtoId == null)
            return true;

        var query = AllEntityQuery<TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var xform, out var meta))
        {
            if (xform.MapID != mapId || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (meta.EntityPrototype?.ID == targetProtoId ||
                (TryComp<RadialConstructionInProgressComponent>(uid, out var progress) && progress.ConstructionId == recipe.ResultConstruction.Id))
            {
                count++;
                if (count >= recipe.MaxCountPerMap.Value)
                {
                    return LimitReached();
                }
            }
        }

        return true;

        bool LimitReached()
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("radial-construction-limit-reached", ("limit", recipe.MaxCountPerMap.Value)), user, user);
            return false;
        }
    }

    /// <summary>
    /// Резервирует место до асинхронного строительства. Освобождение обязательно даже при исключении или отмене.
    /// </summary>
    public bool TryReserveConstruction(EntityUid user, string constructionId, EntityCoordinates location, out ConstructionReservation reservation)
    {
        var mapId = _transform.ToMapCoordinates(location).MapId;
        reservation = new ConstructionReservation(this, user, constructionId, mapId);
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.ResultConstruction.Id == constructionId && !CanConstructOnMap(user, recipe, mapId, false))
                return false;
        }
        _reservations.Add(reservation);
        return true;
    }

    public bool CanCompleteReservation(ConstructionReservation reservation, EntityCoordinates location)
    {
        if (!_reservations.Contains(reservation) || _transform.ToMapCoordinates(location).MapId != reservation.MapId)
            return false;

        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.ResultConstruction.Id == reservation.ConstructionId &&
                !CanConstructOnMap(reservation.User, recipe, reservation.MapId, false, reservation))
                return false;
        }
        return true;
    }

    public void TrackUnfinishedConstruction(ConstructionReservation reservation, EntityUid structure)
    {
        EnsureComp<RadialConstructionInProgressComponent>(structure).ConstructionId = reservation.ConstructionId;
    }

    public sealed class ConstructionReservation : IDisposable
    {
        private readonly RadialConstructionSystem _system;
        public readonly EntityUid User;
        public readonly string ConstructionId;
        public readonly MapId MapId;

        internal ConstructionReservation(RadialConstructionSystem system, EntityUid user, string constructionId, MapId mapId)
        {
            _system = system;
            User = user;
            ConstructionId = constructionId;
            MapId = mapId;
        }

        public void Dispose()
        {
            _system._reservations.Remove(this);
        }
    }
}
