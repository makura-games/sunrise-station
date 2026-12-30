using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.Soul;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Управляет допуском к поиску игрока и стиранию сосуда, извлекает разум инструментом в заданное тело.
/// Ждёт отключившегося игрока и ищет ему замену, если он не вернулся.
/// Проверяет допуски повторно при завершении задержки и перед выполнением глагола стирания.
/// </summary>
public sealed partial class SoulVesselSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private ToggleableGhostRoleSystem _ghostRole = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private GhostRoleSystem _roles = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(GhostRoleSystem));
        SubscribeLocalEvent<GhostRoleRaffleComponent, ComponentStartup>(OnRaffleStarted);
        SubscribeLocalEvent<SoulVesselComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<SoulVesselComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<SoulVesselComponent, UseInHandEvent>(OnUseInHand, before: [typeof(ToggleableGhostRoleSystem)]);
        SubscribeLocalEvent<SoulVesselComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs, after: [typeof(ToggleableGhostRoleSystem)]);
        SubscribeLocalEvent<SoulVesselComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<SoulVesselComponent, SoulReleaseDoAfterEvent>(OnReleaseDoAfter);
        InitializeOffline();
    }

    private void OnRaffleStarted(Entity<GhostRoleRaffleComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<SoulVesselComponent>(ent, out var vessel) && vessel.SearchUntil is { } deadline)
            _roles.SetSoulRaffleDeadline(ent, deadline);
    }

    private void OnMindAdded(Entity<SoulVesselComponent> ent, ref MindAddedMessage args)
    {
        ent.Comp.SearchUntil = null;
    }

    private void OnMindRemoved(Entity<SoulVesselComponent> ent, ref MindRemovedMessage args)
    {
        ent.Comp.OfflineGracePeriod = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateOffline();

        var query = EntityQueryEnumerator<SoulVesselComponent, GhostTakeoverAvailableComponent>();
        while (query.MoveNext(out var uid, out var vessel, out _))
        {
            if (vessel.SearchUntil is not { } deadline || _timing.CurTime < deadline ||
                HasComp<GhostRoleRaffleComponent>(uid) || _mind.TryGetMind(uid, out _, out _))
                continue;

            vessel.SearchUntil = null;
            _ghostRole.Wipe(uid);

            if (vessel.SearchExpiredPopup is { } popup)
                _popup.PopupCoordinates(Loc.GetString(popup), _transform.GetMoverCoordinates(uid));
        }
    }

    private void OnUseInHand(Entity<SoulVesselComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !HasComp<ToggleableGhostRoleComponent>(ent))
            return;

        TryActivateVessel(ent.AsNullable(), args.User);
        args.Handled = true;
    }

    private void OnGetVerbs(Entity<SoulVesselComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!TryComp<ToggleableGhostRoleComponent>(ent, out var toggleable))
            return;

        var wipeText = Loc.GetString(toggleable.WipeVerbText);
        var stopText = Loc.GetString(toggleable.StopSearchVerbText);
        if (!CanManageVessel(ent.AsNullable(), args.User))
        {
            args.Verbs.RemoveWhere(v => v.Text == wipeText || v.Text == stopText);
            return;
        }

        ActivationVerb? stop = null;
        ActivationVerb? wipe = null;

        foreach (var verb in args.Verbs)
        {
            if (verb.Text == stopText)
                stop = verb;
            if (verb.Text == wipeText)
                wipe = verb;
        }

        if (stop != null)
        {
            var stopUser = args.User;
            var stopUid = ent.Owner;
            var stopAction = stop.Act;
            stop.Act = () =>
            {
                if (CanManageVessel((stopUid, null), stopUser))
                {
                    if (TryComp<SoulVesselComponent>(stopUid, out var vesselComp))
                        vesselComp.SearchUntil = null;
                    _roles.CancelSoulSearch(stopUid);
                    stopAction?.Invoke();
                    _adminLogger.Add(LogType.Mind, LogImpact.Low,
                        $"{ToPrettyString(stopUser):user} stopped the soul search of {ToPrettyString(stopUid):vessel}");
                }
            };
        }

        // Сохраняем оформление штатного глагола, добавляя проверку допуска и уведомление перед стиранием.
        if (wipe == null)
            return;

        var user = args.User;
        var uid = ent.Owner;
        wipe.Act = () => TryWipeVessel((uid, null), user);
    }

    private void OnInteractUsing(Entity<SoulVesselComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryStartRelease(ent.AsNullable(), args.User, args.Used);
    }

    private void OnReleaseDoAfter(Entity<SoulVesselComponent> ent, ref SoulReleaseDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        args.Handled = TryReleaseSoul(ent.AsNullable(), args.User, used);
    }

    /// <summary>Проверяет допуск к управлению сосудом, включая настроенный обход для администратора.</summary>
    public bool CanManageVessel(Entity<SoulVesselComponent?> vessel, EntityUid user)
    {
        return IsAvailable(vessel.Owner) && IsAvailable(user) && Resolve(vessel, ref vessel.Comp, false) &&
               ((vessel.Comp.AdminCanManage && _admin.IsAdmin(user)) || IsAllowed(vessel.Comp, user));
    }

    /// <summary>Проверяет допуск пользователя и возможность запуска поиска игрока в пустом сосуде.</summary>
    public bool CanActivateVessel(Entity<SoulVesselComponent?> vessel, EntityUid user, bool quiet = false)
    {
        if (!IsAvailable(vessel.Owner) || !IsAvailable(user) || !Resolve(vessel, ref vessel.Comp, false) ||
            !HasComp<ToggleableGhostRoleComponent>(vessel))
            return false;

        if (!IsAllowed(vessel.Comp, user))
            return Reject(vessel.Comp.NotAllowedPopup, vessel, user, quiet, PopupType.SmallCaution);

        if (_mind.TryGetMind(vessel, out _, out _))
            return Reject(vessel.Comp.FullPopup, vessel, user, quiet);

        if (HasComp<GhostTakeoverAvailableComponent>(vessel))
            return Reject(vessel.Comp.SearchingPopup, vessel, user, quiet);

        if (vessel.Comp.RequireSoulForSearch)
            return Reject(vessel.Comp.MissingSoulPopup, vessel, user, quiet, PopupType.Small);

        return true;
    }

    /// <summary>Запускает существующую гостроль сосуда, обновляет внешний вид и сообщает пользователю о поиске.</summary>
    public bool TryActivateVessel(Entity<SoulVesselComponent?> vessel, EntityUid user)
    {
        if (!CanActivateVessel(vessel, user) || !Resolve(vessel, ref vessel.Comp))
            return false;

        StartSearch(vessel);
        _adminLogger.Add(LogType.Mind, LogImpact.Low,
            $"{ToPrettyString(user):user} started the soul search of {ToPrettyString(vessel):vessel}");
        Popup(vessel.Comp.StartSearchPopup, vessel, user);

        return true;
    }

    /// <summary>Открывает гостроль сосуда и ограничивает поиск по времени, если задан SearchDuration.</summary>
    /// <remarks>Допуск пользователя и заполненность сосуда проверяет вызывающий код.</remarks>
    internal void StartSearch(Entity<SoulVesselComponent?> vessel)
    {
        if (!Resolve(vessel, ref vessel.Comp))
            return;

        _ghostRole.ActivateGhostRole(vessel.Owner);
        vessel.Comp.SearchUntil = null;

        if (vessel.Comp.SearchDuration is { } duration)
        {
            vessel.Comp.SearchUntil = _timing.CurTime + duration;
            _roles.BeginSoulSearch(vessel, duration);
        }

        _appearance.SetData(vessel, ToggleableGhostRoleVisuals.Status, ToggleableGhostRoleStatus.Searching);
    }

    /// <summary>Стирает разум штатной системой гостролей после проверки допуска, затем уведомляет подписчиков сосуда.</summary>
    public bool TryWipeVessel(Entity<SoulVesselComponent?> vessel, EntityUid user)
    {
        if (!CanManageVessel(vessel, user) ||
            !TryComp<ToggleableGhostRoleComponent>(vessel, out var toggleable) ||
            !_mind.TryGetMind(vessel, out var mindId, out var mind))
            return false;

        var playerLog = GetPlayerName(mind);
        if (!TryEvictMind(vessel, mindId, user))
            return false;

        _adminLogger.Add(LogType.Mind, LogImpact.High,
            $"{ToPrettyString(user):user} wiped the mind of {playerLog} from {ToPrettyString(vessel):vessel}");
        Popup(toggleable.WipeVerbPopup, vessel, user, PopupType.Large);

        return true;
    }

    /// <summary>Превращает разум из сосуда в призрака и уведомляет подписчиков.</summary>
    private bool TryEvictMind(EntityUid vessel, EntityUid mindId, EntityUid? user)
    {
        _ghostRole.Wipe(vessel);
        if (_mind.TryGetMind(vessel, out _, out _))
            return false;

        var ev = new SoulVesselEmptyingEvent(user, mindId);
        RaiseLocalEvent(vessel, ref ev);
        return true;
    }

    /// <summary>Проверяет инструмент, допуск извлекающего и наличие разума либо активного поиска в сосуде.</summary>
    public bool CanReleaseSoul(Entity<SoulVesselComponent?> vessel, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!IsAvailable(vessel.Owner) || !IsAvailable(user) || !IsAvailable(used) ||
            !Resolve(vessel, ref vessel.Comp, false) || vessel.Comp.ReleaseDelay < TimeSpan.Zero ||
            vessel.Comp.ReleaseToolWhitelist == null ||
            _whitelist.IsWhitelistFail(vessel.Comp.ReleaseToolWhitelist, used) ||
            _whitelist.IsWhitelistFail(vessel.Comp.ReleaseUserWhitelist, user) ||
            _whitelist.IsWhitelistPass(vessel.Comp.ReleaseUserBlacklist, user))
            return false;

        if (!_mind.TryGetMind(vessel, out _, out _) && !HasComp<GhostTakeoverAvailableComponent>(vessel))
            return Reject(vessel.Comp.ReleaseEmptyPopup, vessel, user, quiet, PopupType.SmallCaution);

        return true;
    }

    /// <summary>Начинает извлечение души с задержкой, прерываемой движением или уроном.</summary>
    public bool TryStartRelease(Entity<SoulVesselComponent?> vessel, EntityUid user, EntityUid used)
    {
        if (!CanReleaseSoul(vessel, user, used) || !Resolve(vessel, ref vessel.Comp))
            return false;

        var args = new DoAfterArgs(EntityManager, user, vessel.Comp.ReleaseDelay,
            new SoulReleaseDoAfterEvent(), vessel.Owner, target: vessel.Owner, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _audio.PlayPvs(vessel.Comp.ReleaseSound, vessel.Owner);
        Popup(vessel.Comp.ReleaseStartPopup, vessel, user);

        return true;
    }

    /// <summary>Извлекает разум в настроенное тело либо останавливает поиск игрока, если разум ещё не появился.</summary>
    /// <remarks>После успешного переноса уведомляет подписчиков и расходует сосуд.</remarks>
    public bool TryReleaseSoul(Entity<SoulVesselComponent?> vessel, EntityUid user, EntityUid used)
    {
        if (!CanReleaseSoul(vessel, user, used) || !Resolve(vessel, ref vessel.Comp))
            return false;

        if (!_mind.TryGetMind(vessel, out var mindId, out var mind))
        {
            vessel.Comp.SearchUntil = null;
            _roles.CancelSoulSearch(vessel);
            _ghostRole.Wipe(vessel);
            Popup(vessel.Comp.ReleaseSearchStoppedPopup, vessel, user, PopupType.Medium);
            _adminLogger.Add(LogType.Mind, LogImpact.Low,
                $"{ToPrettyString(user):user} stopped the soul search of {ToPrettyString(vessel):vessel} with {ToPrettyString(used):tool}");

            return true;
        }

        var playerLog = GetPlayerName(mind);
        EntityUid? body = vessel.Comp.ReleasedBodyPrototype is { } prototype
            ? Spawn(prototype, _transform.GetMoverCoordinates(vessel.Owner))
            : null;
        _mind.TransferTo(mindId, body, ghostCheckOverride: vessel.Comp.ReleaseGhostCheckOverride);

        if (body is { } destination)
        {
            if (!_mind.TryGetMind(destination, out var transferred, out _) || transferred != mindId)
            {
                QueueDel(destination);

                return false;
            }
        }
        else if (_mind.TryGetMind(vessel, out _, out _))
        {
            return false;
        }

        var ev = new SoulVesselEmptyingEvent(user, mindId);
        RaiseLocalEvent(vessel.Owner, ref ev);
        _adminLogger.Add(LogType.Mind, LogImpact.High,
            $"{ToPrettyString(user):user} released the soul of {playerLog} from {ToPrettyString(vessel):vessel} into {ToPrettyString(body):body} with {ToPrettyString(used):tool}");
        Popup(vessel.Comp.ReleaseSuccessPopup, user, user, PopupType.Medium);

        if (vessel.Comp.DeleteOnRelease)
            QueueDel(vessel.Owner);
        return true;
    }

    /// <summary>Проверяет, что сущность существует и не ожидает удаления.</summary>
    internal bool IsAvailable(EntityUid uid) => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool IsAllowed(SoulVesselComponent comp, EntityUid user) =>
        !_whitelist.IsWhitelistFail(comp.UserWhitelist, user) && !_whitelist.IsWhitelistPass(comp.UserBlacklist, user);

    /// <summary>Сообщает пользователю об отказе, если проверка не тихая.</summary>
    /// <returns>Всегда false, чтобы сразу вернуть результат проверки.</returns>
    internal bool Reject(LocId? popup, EntityUid source, EntityUid user, bool quiet, PopupType type = PopupType.Medium)
    {
        if (!quiet)
            Popup(popup, source, user, type);
        return false;
    }

    private void Popup(LocId? popup, EntityUid source, EntityUid user, PopupType type = PopupType.Small)
    {
        if (popup is { } message)
            _popup.PopupEntity(Loc.GetString(message, ("target", source)), source, user, type);
    }
}
