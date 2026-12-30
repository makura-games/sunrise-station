using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.Soul;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Запускает захват души с задержкой, повторно проверяет условия и переносит разум в сосуд.
/// При поглощении цели может сбросить её экипировку, создать останки и открыть гостроль для замены отключённого игрока.
/// </summary>
public sealed partial class SoulCaptureSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SoulVesselSystem _vessel = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _consumingTargets = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SoulCaptureComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<SoulCaptureComponent, SoulCaptureDoAfterEvent>(OnCaptureDoAfter);
    }

    private void OnAfterInteract(Entity<SoulCaptureComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (TryStartCapture(ent.AsNullable(), args.User, target))
            args.Handled = true;
    }

    private void OnCaptureDoAfter(Entity<SoulCaptureComponent> ent, ref SoulCaptureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = TryCaptureSoul(ent.AsNullable(), args.User, target);
    }

    /// <summary>Запускает задержку захвата души, прерываемую при движении или получении урона пользователем.</summary>
    /// <returns>true, если задержка успешно запущена.</returns>
    public bool TryStartCapture(Entity<SoulCaptureComponent?> vessel, EntityUid user, EntityUid target)
    {
        if (!CanCaptureSoul(vessel, user, target, out var isBrain) || !Resolve(vessel, ref vessel.Comp))
            return false;

        var duration = isBrain ? vessel.Comp.CaptureBrainTime : vessel.Comp.CaptureBodyTime;
        if (!float.IsFinite(duration) || duration < 0)
            return false;

        var args = new DoAfterArgs(EntityManager,
            user,
            TimeSpan.FromSeconds(duration),
            new SoulCaptureDoAfterEvent(),
            vessel.Owner,
            target: target,
            used: vessel.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        if (vessel.Comp.StartPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup, ("target", target)), target, user);
        return true;
    }

    /// <summary>Проверяет допуск пользователя, заполненность сосуда и допустимость захвата разума цели.</summary>
    /// <remarks>Результат isBrain определяет выбор длительности захвата; quiet подавляет сообщения об отказе.</remarks>
    public bool CanCaptureSoul(Entity<SoulCaptureComponent?> vessel,
        EntityUid user,
        EntityUid target,
        out bool isBrain,
        bool quiet = false)
    {
        isBrain = false;
        if (!_vessel.IsAvailable(vessel) || !_vessel.IsAvailable(user) || !_vessel.IsAvailable(target) ||
            !Resolve(vessel, ref vessel.Comp, false))
            return false;

        var comp = vessel.Comp;
        var detachedBrain = comp.AllowDetachedBrain && HasComp<BodyComponent>(target) &&
                            !HasComp<MobStateComponent>(target) &&
                            _body.EnumerateOrgans<BrainComponent>(target).Any(organ =>
                                !_whitelist.IsWhitelistPass(comp.TargetBlacklist, organ.Owner));
        if (target == vessel.Owner || target == user ||
            _whitelist.IsWhitelistPass(comp.TargetBlacklist, target) ||
            (!detachedBrain && _whitelist.IsWhitelistFail(comp.TargetWhitelist, target)))
            return false;

        if (_whitelist.IsWhitelistFail(comp.UserWhitelist, user) ||
            _whitelist.IsWhitelistPass(comp.UserBlacklist, user))
            return _vessel.Reject(comp.NotAllowedPopup, vessel.Owner, user, quiet, PopupType.SmallCaution);

        if (_mind.TryGetMind(vessel.Owner, out _, out _))
            return _vessel.Reject(comp.FullPopup, vessel.Owner, user, quiet);

        if (HasComp<GhostTakeoverAvailableComponent>(vessel.Owner))
            return _vessel.Reject(comp.SearchingPopup, vessel.Owner, user, quiet);

        isBrain = detachedBrain || _whitelist.IsWhitelistPass(comp.BrainWhitelist, target);
        if (!isBrain)
        {
            if (!TryComp<MobStateComponent>(target, out var state))
                return false;

            if (!_mobState.IsDead(target, state) && !(comp.AllowCritical && _mobState.IsCritical(target, state)))
                return _vessel.Reject(comp.TargetAlivePopup, target, user, quiet, PopupType.MediumCaution);
        }

        if (!_mind.TryGetMind(target, out _, out _))
            return _vessel.Reject(comp.NoSoulPopup, target, user, quiet, PopupType.MediumCaution);

        if (IsSoulBanned(vessel, target))
            return _vessel.Reject(comp.UnsuitableSoulPopup, target, user, quiet, PopupType.MediumCaution);

        // Поиск замены допустим только при поглощении цели, иначе одна душа создаст несколько гостролей.
        return CanConsumeSoul(vessel.Owner, target, comp.Consumption);
    }

    /// <summary>Сразу захватывает душу после проверки условий и применяет настройки поглощения цели.</summary>
    /// <remarks>Захват с задержкой запускается через TryStartCapture. При поиске замены отключённого игрока активируется гостроль.</remarks>
    public bool TryCaptureSoul(Entity<SoulCaptureComponent?> vessel, EntityUid user, EntityUid target)
    {
        if (!CanCaptureSoul(vessel, user, target, out var isBrain) || !Resolve(vessel, ref vessel.Comp) ||
            !_mind.TryGetMind(target, out var mindId, out _))
            return false;

        if (!TryConsumeSoul(vessel.Owner, target, vessel.Comp.Consumption, out var searching, consumeBody: !isBrain, user: user))
            return false;

        var ev = new SoulCapturedEvent(user, target, mindId, isBrain, searching);
        RaiseLocalEvent(vessel.Owner, ref ev);

        if (searching && TryComp<SoulVesselComponent>(vessel.Owner, out var search) && search.StartSearchPopup is { } start)
            _popup.PopupEntity(Loc.GetString(start), vessel.Owner, user, PopupType.Medium);
        else if (vessel.Comp.SuccessPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), vessel.Owner, user, PopupType.Medium);
        return true;
    }

    /// <summary>Проверяет бан роли у подключённого игрока, чей разум находится в цели.</summary>
    internal bool IsCaptureRoleBanned(EntityUid target, ProtoId<AntagPrototype> role)
    {
        return _mind.TryGetMind(target, out _, out var mind) && _vessel.IsRoleBanned(mind, role);
    }

    /// <summary>Проверяет, запрещает ли бан роли сосуда захватить разум цели.</summary>
    private bool IsSoulBanned(EntityUid vessel, EntityUid target)
    {
        return TryComp<SoulVesselComponent>(vessel, out var comp) &&
               comp.CaptureRole is { } role && IsCaptureRoleBanned(target, role);
    }

    /// <summary>Проверяет доступность тела и пустого сосуда для переноса разума без правил ручного захвата.</summary>
    public bool CanConsumeSoul(EntityUid vessel, EntityUid target, SoulConsumptionSettings settings)
    {
        return vessel != target && _vessel.IsAvailable(vessel) && _vessel.IsAvailable(target) &&
               !IsSoulBanned(vessel, target) &&
               !_consumingTargets.Contains(target) && !_consumingTargets.Contains(vessel) &&
               !_mind.TryGetMind(vessel, out _, out _) && !HasComp<GhostTakeoverAvailableComponent>(vessel) &&
               (!settings.RequireMind || _mind.TryGetMind(target, out _, out _)) &&
               (!settings.SearchForOfflineSoul ||
                (settings.DeleteTarget && HasComp<SoulVesselComponent>(vessel) &&
                 HasComp<ToggleableGhostRoleComponent>(vessel)));
    }

    /// <summary>Переносит разум либо запускает поиск замены, затем поглощает тело согласно настройкам.</summary>
    /// <remarks>Допуск пользователя и состояние жертвы проверяет вызывающая механика. consumeBody=false сохраняет экипировку и не создаёт останки.
    /// Недавно отключившийся игрок попадает в сосуд сам, а замену ему сосуд ищет после <see cref="SoulConsumptionSettings.OfflineGracePeriod"/>.
    /// Параметр user нужен только для журнала администратора.</remarks>
    public bool TryConsumeSoul(EntityUid vessel,
        EntityUid target,
        SoulConsumptionSettings settings,
        out bool searching,
        bool consumeBody = true,
        EntityUid? user = null)
    {
        searching = false;
        if (!CanConsumeSoul(vessel, target, settings))
            return false;

        // События переноса могут повторно запустить поглощение того же тела или заполнение сосуда.
        _consumingTargets.Add(target);
        _consumingTargets.Add(vessel);

        try
        {
            var hasMind = _mind.TryGetMind(target, out var mindId, out var mind);
            var offline = settings.SearchForOfflineSoul && !_vessel.IsConnected(mind);
            searching = offline && _vessel.IsOfflineFor(mind, settings.OfflineGracePeriod);

            // После переноса тело уже не связано с игроком, поэтому описываем их для журнала заранее.
            var targetLog = ToPrettyString(target);
            var playerLog = _vessel.GetPlayerName(mind);

            if (searching)
            {
                // Мозг удаляется только в конце тика. Освобождаем разум до запуска гостроли,
                // чтобы за это время источник не использовали повторно.
                if (!consumeBody && hasMind)
                {
                    _mind.TransferTo(mindId, null, ghostCheckOverride: settings.GhostCheckOverride);

                    if (_mind.TryGetMind(target, out _, out _))
                        return false;
                }

                _vessel.StartSearch(vessel);
            }
            else if (hasMind)
            {
                _mind.TransferTo(mindId, vessel, ghostCheckOverride: settings.GhostCheckOverride);

                if (!_mind.TryGetMind(vessel, out var transferredMind, out _) || transferredMind != mindId)
                    return false;

                if (offline)
                    _vessel.WaitForOfflinePlayer(vessel, settings.OfflineGracePeriod);
            }

            var outcome = searching ? "searching for a replacement"
                : !hasMind ? "no mind"
                : offline ? "waiting for the offline player"
                : "mind transferred";
            if (user is { } captor)
            {
                _adminLogger.Add(LogType.Mind, LogImpact.High,
                    $"{ToPrettyString(captor):user} captured the soul of {targetLog:target} (player: {playerLog}) into {ToPrettyString(vessel):vessel}: {outcome}");
            }
            else
            {
                _adminLogger.Add(LogType.Mind, LogImpact.High,
                    $"The soul of {targetLog:target} (player: {playerLog}) was captured into {ToPrettyString(vessel):vessel}: {outcome}");
            }

            if (consumeBody)
            {
                if (settings.DropEquipment)
                    DropEquipment(target);
                if (settings.BodyRemainsPrototype is { } remains)
                    Spawn(remains, _transform.GetMoverCoordinates(settings.RemainsAtVessel ? vessel : target));
            }

            if (settings.DeleteTarget)
                QueueDel(target);
            return true;
        }
        finally
        {
            _consumingTargets.Remove(target);
            _consumingTargets.Remove(vessel);
        }
    }

    private void DropEquipment(EntityUid target)
    {
        if (_inventory.TryGetContainerSlotEnumerator(target, out var slots))
        {
            while (slots.NextItem(out var item, out var slot))
            {
                _inventory.TryUnequip(target, slot.Name, silent: true, force: true);
                _transform.DropNextTo(item, target);
            }
        }

        var heldItems = new List<EntityUid>();
        foreach (var item in _hands.EnumerateHeld(target))
        {
            heldItems.Add(item);
        }

        foreach (var item in heldItems)
        {
            _hands.TryDrop(target, item, checkActionBlocker: false);
        }
    }
}
