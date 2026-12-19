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
    public IReadOnlyCollection<ConstructionReservation> Reservations => _reservations;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadialBuilderMaterialComponent, UseInHandEvent>(OnUseInHand);
        InitializeQuotaIndex();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _reservations.Clear();
            ClearQuotaIndex();
        });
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
        var failureReasons = new Dictionary<ProtoId<RadialStructureRecipePrototype>, string>();
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.Category != ent.Comp.Category)
                continue;

            if (!CanConstruct(user, recipe, quiet: true, out var failureReason))
            {
                limitReached.Add(recipe.ID);
                if (!string.IsNullOrEmpty(failureReason))
                    failureReasons[recipe.ID] = failureReason;
            }
        }

        SetPersonalLimitReachedRecipes(ent.Owner, user, limitReached, failureReasons);
    }

    /// <summary>
    /// Обновляет список достигнутых лимитов одного пользователя без замены списков остальных.
    /// </summary>
    public void SetPersonalLimitReachedRecipes(
        EntityUid owner,
        EntityUid actor,
        HashSet<ProtoId<RadialStructureRecipePrototype>> limitReachedRecipes,
        Dictionary<ProtoId<RadialStructureRecipePrototype>, string>? failureReasons = null)
    {
        _ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(owner, RadialConstructionUiKey.Key, out var state);
        var actorNet = GetNetEntity(actor);
        var personalLimits = state == null
            ? new Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>()
            : new Dictionary<NetEntity, HashSet<ProtoId<RadialStructureRecipePrototype>>>(state.PersonalLimitReachedRecipes);
        personalLimits[actorNet] = new HashSet<ProtoId<RadialStructureRecipePrototype>>(limitReachedRecipes);

        var personalReasons = state == null
            ? new Dictionary<NetEntity, Dictionary<ProtoId<RadialStructureRecipePrototype>, string>>()
            : new Dictionary<NetEntity, Dictionary<ProtoId<RadialStructureRecipePrototype>, string>>(state.PersonalFailureReasons);
        if (failureReasons is { Count: > 0 })
            personalReasons[actorNet] = new Dictionary<ProtoId<RadialStructureRecipePrototype>, string>(failureReasons);
        else
            personalReasons.Remove(actorNet);

        _ui.SetUiState(owner, RadialConstructionUiKey.Key,
            new RadialConstructionBoundUserInterfaceState(
                state?.LimitReachedRecipes ?? new HashSet<ProtoId<RadialStructureRecipePrototype>>(),
                personalLimits,
                personalReasons));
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
            if (recipe.ResultConstruction.Id != constructionId)
                continue;

            if (!CanConstruct(user, recipe, quiet))
                return false;
        }

        return true;
    }

    public bool CanConstruct(EntityUid user, RadialStructureRecipePrototype recipe, bool quiet = false)
    {
        return CanConstruct(user, recipe, quiet, out _);
    }

    public bool CanConstruct(EntityUid user, RadialStructureRecipePrototype recipe, bool quiet, out string? failureReason)
    {
        failureReason = null;
        if (!_xformQuery.TryGetComponent(user, out var userXform))
            return false;

        return CanConstructOnMap(user, recipe, userXform.Coordinates, quiet, null, out failureReason);
    }

    private bool CanConstructOnMap(EntityUid user, RadialStructureRecipePrototype recipe, EntityCoordinates location, bool quiet, ConstructionReservation? ownReservation = null)
    {
        return CanConstructOnMap(user, recipe, location, quiet, ownReservation, out _);
    }

    private bool CanConstructOnMap(
        EntityUid user,
        RadialStructureRecipePrototype recipe,
        EntityCoordinates location,
        bool quiet,
        ConstructionReservation? ownReservation,
        out string? failureReason)
    {
        failureReason = null;
        var attempt = new RadialConstructionAttemptEvent(user, recipe.ResultConstruction.Id, location, ownReservation, Recipe: recipe);
        RaiseLocalEvent(ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.Failure is { } failure)
            {
                failureReason = attempt.FailureArgs is { } args
                    ? Loc.GetString(failure, args)
                    : Loc.GetString(failure);
                if (!quiet)
                    _popup.PopupEntity(failureReason, user, user);
            }
            return false;
        }

        if (recipe.MaxCountPerMap == null)
            return true;

        var mapId = _transform.ToMapCoordinates(location).MapId;
        var count = 0;
        foreach (var reservation in _reservations)
        {
            if (reservation != ownReservation && reservation.MapId == mapId && reservation.ConstructionId == recipe.ResultConstruction.Id)
                count++;
        }

        if (recipe.MaxCountPerMap <= count)
        {
            failureReason = LimitReached();
            return false;
        }

        var targetProtoId = ResolveResultPrototype(user, recipe);
        if (targetProtoId == null)
            return false;
        EnsureQuotaIndex();

        if (_quotaByMap.TryGetValue(mapId, out var entities))
        {
            foreach (var uid in entities)
            {
                if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                    continue;

                var entry = _quotaEntries[uid];
                if ((targetProtoId != null && entry.Prototype == targetProtoId) ||
                    entry.ConstructionId == recipe.ResultConstruction.Id)
                {
                    count++;
                    if (count >= recipe.MaxCountPerMap.Value)
                    {
                        failureReason = LimitReached();
                        return false;
                    }
                }
            }
        }

        return true;

        string LimitReached()
        {
            var reason = Loc.GetString("radial-construction-limit-reached", ("limit", recipe.MaxCountPerMap.Value));
            if (!quiet)
                _popup.PopupEntity(reason, user, user);
            return reason;
        }
    }

    /// <summary>
    /// Резервирует место до асинхронного строительства. Освобождение обязательно даже при исключении или отмене.
    /// </summary>
    public bool TryReserveConstruction(EntityUid user, string constructionId, EntityCoordinates location, out ConstructionReservation reservation)
    {
        var mapId = _transform.ToMapCoordinates(location).MapId;
        reservation = default!;
        var requiresFreeClockworkArea = false;
        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.ResultConstruction.Id != constructionId)
                continue;
            requiresFreeClockworkArea |= recipe.RequiresFreeClockworkArea;
            if (!CanConstructOnMap(user, recipe, location, false))
                return false;
        }
        reservation = new ConstructionReservation(this, user, constructionId, mapId, location, requiresFreeClockworkArea);
        _reservations.Add(reservation);
        _quotaMenusDirty = true;
        return true;
    }

    public bool CanCompleteReservation(ConstructionReservation reservation, EntityCoordinates location)
    {
        if (!_reservations.Contains(reservation) || _transform.ToMapCoordinates(location).MapId != reservation.MapId)
            return false;

        foreach (var recipe in _proto.EnumeratePrototypes<RadialStructureRecipePrototype>())
        {
            if (recipe.ResultConstruction.Id == reservation.ConstructionId &&
                !CanConstructOnMap(reservation.User, recipe, location, false, reservation))
                return false;
        }
        return true;
    }

    public void TrackUnfinishedConstruction(ConstructionReservation reservation, EntityUid structure)
    {
        EnsureComp<RadialConstructionInProgressComponent>(structure).ConstructionId = reservation.ConstructionId;
        RefreshQuotaEntity(structure);
    }

    public sealed class ConstructionReservation : IDisposable
    {
        private readonly RadialConstructionSystem _system;
        public readonly EntityUid User;
        public readonly string ConstructionId;
        public readonly MapId MapId;
        public readonly EntityCoordinates Location;
        /// <summary>Рецепт резервирует свободную область для культовой постройки.</summary>
        public readonly bool RequiresFreeClockworkArea;

        internal ConstructionReservation(RadialConstructionSystem system, EntityUid user, string constructionId, MapId mapId, EntityCoordinates location, bool requiresFreeClockworkArea)
        {
            _system = system;
            User = user;
            ConstructionId = constructionId;
            MapId = mapId;
            Location = location;
            RequiresFreeClockworkArea = requiresFreeClockworkArea;
        }

        public void Dispose()
        {
            if (_system._reservations.Remove(this))
                _system._quotaMenusDirty = true;
        }
    }
}
