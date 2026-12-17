using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

public sealed partial class CogscarabFabricatorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private GhostRoleSystem _ghostRoles = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabFabricatorComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<CogscarabFabricatorComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<CogscarabFabricatorComponent, DisguiseStateChangedEvent>(OnDisguiseChanged);
        SubscribeLocalEvent<CogscarabFabricatorComponent, TakeGhostRoleEvent>(OnTakeRole);
        SubscribeLocalEvent<CogscarabFabricatorComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnDisguiseChanged(Entity<CogscarabFabricatorComponent> ent, ref DisguiseStateChangedEvent args)
    {
        if (!args.Disguised)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);

        UpdateRole(ent, !args.Disguised && Transform(ent).Anchored);
    }

    private void OnStartup(Entity<CogscarabFabricatorComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.NextProduction == TimeSpan.Zero)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);

        ReconcileProducedEntities(ent.AsNullable());
        UpdateVisualState(ent.Owner);
    }

    private void OnAnchorChanged(Entity<CogscarabFabricatorComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);

        UpdateVisualState(ent.Owner, args.Anchored);
        UpdateRole(ent, args.Anchored && !_disguise.IsDisguised(ent));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<CogscarabFabricatorComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var fab, out var xform))
        {
            if (Paused(uid) || !xform.Anchored || _disguise.IsDisguised(uid))
                continue;

            if (fab.OccupiedSlots >= fab.MaxActiveDrones)
                continue;

            if (curTime < fab.NextProduction)
                continue;

            fab.NextProduction = curTime + TimeSpan.FromSeconds(fab.ProductionInterval);

            fab.ReadySlots++;
            UpdateRole((uid, fab), true);

            if (fab.ProduceSound != null)
                _audio.PlayPvs(fab.ProduceSound, uid);

            _popup.PopupCoordinates(Loc.GetString("clockwork-fabricator-produced-scarab"), xform.Coordinates);
        }
    }

    private void UpdateRole(Entity<CogscarabFabricatorComponent> ent, bool operational)
    {
        if (!operational || ent.Comp.ReadySlots <= 0 || ent.Comp.ProducedEntities.Count >= ent.Comp.MaxActiveDrones)
        {
            RemComp<GhostRoleComponent>(ent);
            return;
        }

        if (HasComp<GhostRoleComponent>(ent))
            return;

        var role = EnsureComp<GhostRoleComponent>(ent);
        role.MindRoles = ["MindRoleClockworkCultist"];
        role.RoleName = "clockwork-cogscarab-role-name";
        role.RoleDescription = "clockwork-cogscarab-role-description";
        role.RoleRules = "clockwork-cogscarab-role-rules";
    }

    private void OnTakeRole(Entity<CogscarabFabricatorComponent> ent, ref TakeGhostRoleEvent args)
    {
        if (!args.TookRole)
            args.TookRole = TrySpawnScarab(ent.AsNullable(), args.Player);
    }

    public bool CanSpawnScarab(Entity<CogscarabFabricatorComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) && !TerminatingOrDeleted(ent) &&
               !EntityManager.IsQueuedForDeletion(ent) && !MetaData(ent).EntityPaused &&
               ent.Comp.ReadySlots > 0 && ent.Comp.ProducedEntities.Count < ent.Comp.MaxActiveDrones &&
               Transform(ent).Anchored && !_disguise.IsDisguised(ent) && HasComp<GhostRoleComponent>(ent);
    }

    public bool TrySpawnScarab(Entity<CogscarabFabricatorComponent?> ent, Robust.Shared.Player.ICommonSession player)
    {
        if (!CanSpawnScarab(ent) || !Resolve(ent, ref ent.Comp, false))
            return false;

        ent.Comp.ReadySlots--;
        var coords = Transform(ent).Coordinates;
        var scarab = Spawn(ent.Comp.ScarabPrototype, coords);
        Comp<CogscarabComponent>(scarab).Fabricator = ent.Owner;
        ent.Comp.ProducedEntities.Add(scarab);
        _ghostRoles.GhostRoleInternalCreateMindAndTransfer(player, ent.Owner, scarab);
        UpdateRole((ent.Owner, ent.Comp), true);
        _audio.PlayPvs(ent.Comp.BootSound, coords);
        _popup.PopupCoordinates(Loc.GetString("clockwork-cogscarab-activated"), coords, PopupType.Medium);
        return true;
    }

    private void OnTerminating(Entity<CogscarabFabricatorComponent> ent, ref EntityTerminatingEvent args)
    {
        foreach (var uid in ent.Comp.ProducedEntities)
        {
            if (TryComp<CogscarabComponent>(uid, out var scarab))
                scarab.Fabricator = null;
            else if (TryComp<CogscarabShellComponent>(uid, out var shell))
                shell.Fabricator = null;
        }
    }

    /// <summary>
    /// Восстанавливает обратные ссылки после загрузки и исключает устаревшие записи сохранённого списка.
    /// </summary>
    public void ReconcileProducedEntities(Entity<CogscarabFabricatorComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent.Owner))
            return;

        var wasFull = ent.Comp.OccupiedSlots >= ent.Comp.MaxActiveDrones;
        for (var i = ent.Comp.ProducedEntities.Count - 1; i >= 0; i--)
        {
            var produced = ent.Comp.ProducedEntities[i];
            if (TerminatingOrDeleted(produced) || EntityManager.IsQueuedForDeletion(produced) || _mobState.IsDead(produced))
            {
                ent.Comp.ProducedEntities.RemoveAt(i);
                continue;
            }

            if (TryComp<CogscarabShellComponent>(produced, out var shell))
                shell.Fabricator = ent.Owner;
            else if (TryComp<CogscarabComponent>(produced, out var scarab))
                scarab.Fabricator = ent.Owner;
            else
                ent.Comp.ProducedEntities.RemoveAt(i);
        }

        if (wasFull && ent.Comp.OccupiedSlots < ent.Comp.MaxActiveDrones)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);

        UpdateRole((ent.Owner, ent.Comp), Transform(ent).Anchored && !_disguise.IsDisguised(ent));
    }

    /// <summary>
    /// Освобождает слот и запускает новый производственный интервал при выходе из заполненного состояния.
    /// </summary>
    public void ReleaseSlot(Entity<CogscarabFabricatorComponent?> ent, EntityUid produced)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent.Owner))
            return;

        var wasFull = ent.Comp.OccupiedSlots >= ent.Comp.MaxActiveDrones;
        if (!ent.Comp.ProducedEntities.Remove(produced))
            return;

        if (wasFull && ent.Comp.OccupiedSlots < ent.Comp.MaxActiveDrones)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);
    }

    /// <summary>
    /// Заменяет оболочку активированным скарабеем без освобождения слота и переноса производственного таймера.
    /// </summary>
    public void ReplaceShell(Entity<CogscarabFabricatorComponent?> ent, EntityUid shell, EntityUid scarab)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent.Owner))
            return;

        var index = ent.Comp.ProducedEntities.IndexOf(shell);
        if (index >= 0)
            ent.Comp.ProducedEntities[index] = scarab;
    }

    private void UpdateVisualState(EntityUid uid, bool? anchoredOverride = null)
    {
        var isAnchored = anchoredOverride ?? (_xformQuery.TryGetComponent(uid, out var xform) && xform.Anchored);
        _appearance.SetData(
            uid,
            CogscarabFabricatorVisuals.State,
            isAnchored ? CogscarabFabricatorVisualState.On : CogscarabFabricatorVisualState.Off);
    }
}
