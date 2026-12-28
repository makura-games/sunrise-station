using Content.Server.Destructible;
using Content.Shared._Sunrise.Helpers;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Content.Server._Sunrise.Popups;
using Content.Shared._Sunrise.Popups;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.DamageOverlay;

/// <summary>
/// Отправляет фактически нанесённый урон по типам и суммарное лечение одной группой плашек.
/// </summary>
public sealed partial class SunriseDamagePopupSystem : EntitySystem
{
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetConfigurationManager _config = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SunriseFloatingPopupSystem _popups = default!;
    [Dependency] private SunriseFloatingPopupStyleSystem _styles = default!;
    [Dependency] private ISharedPlayerManager _player = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(0.1);
    private readonly Dictionary<(EntityUid Target, ICommonSession Recipient), PendingDamage> _pending = new();

    private sealed class PendingDamage(NetEntity source, uint startTick, TimeSpan due, bool structure)
    {
        public readonly NetEntity Source = source;
        public readonly TimeSpan Due = due;
        public readonly uint StartTick = startTick;
        public TimeSpan NextRefresh;
        public bool Dirty;
        public readonly bool Structure = structure;
        public readonly Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2> Damage = new();
        public FixedPoint2 Healing;
        public MapCoordinates? Position;
    }

    private readonly List<(EntityUid Target, ICommonSession Recipient)> _expired = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SunriseDamagePopupComponent, DamageChangedEvent>(OnDamageChange,
            before: [typeof(DestructibleSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _pending.Clear());
    }

    private void OnDamageChange(Entity<SunriseDamagePopupComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } damageDelta || TerminatingOrDeleted(ent.Owner) ||
            !_xformQuery.TryComp(ent.Owner, out var targetTransform))
            return;

        ICommonSession? targetSession = null;
        _player.TryGetSessionByEntity(ent, out targetSession);

        ICommonSession? originSession = null;
        if (args.Origin is { } origin && !TerminatingOrDeleted(origin) &&
            !_player.TryGetSessionByEntity(origin, out originSession) &&
            _xformQuery.TryGetComponent(origin, out var transform))
        {
            // Для оружия получателем остаётся игрок, которому принадлежит родительская сущность.
            _player.TryGetSessionByEntity(transform.ParentUid, out originSession);
        }

        if (targetSession == null && originSession == null)
            return;

        // Фоновое облучение и отравление не должны выдавать причину урона даже в старом режиме.
        var indirect = args.Origin == null || args.Origin == ent.Owner;
        if (indirect)
        {
            damageDelta = FilterIndirectDamage(damageDelta);
            if (damageDelta.DamageDict.Count == 0)
                return;
        }

        if (targetSession != null)
            AddRecipient(targetSession, ent, targetTransform, damageDelta, indirect);

        if (originSession != null && originSession != targetSession)
            AddRecipient(originSession, ent, targetTransform, damageDelta, indirect);
    }

    internal static DamageSpecifier FilterIndirectDamage(DamageSpecifier delta)
    {
        DamageSpecifier? filtered = null;
        foreach (var (type, amount) in delta.DamageDict)
        {
            if (amount <= 0 || type.Id is not ("Poison" or "Radiation"))
                continue;

            filtered ??= new DamageSpecifier(delta);
            filtered.DamageDict.Remove(type);
        }

        return filtered ?? delta;
    }

    private void AddRecipient(ICommonSession session, Entity<SunriseDamagePopupComponent> ent,
        TransformComponent transform, DamageSpecifier delta, bool indirect)
    {
        if (IsDisabledByClient(session, ent, ent.Comp.IsStructure))
            return;

        if (_config.GetClientCVar(session.Channel, SunriseCCVars.EnhancedDamagePopups))
        {
            QueueDamage(session, ent, transform, delta, indirect);
            return;
        }

        var total = delta.GetTotal();
        if (total <= 0 && (total == 0 || indirect && total >= -1 || !_config.GetClientCVar(session.Channel, SunriseCCVars.PopupHealing)))
            return;

        if (!_config.GetClientCVar(session.Channel, SunriseCCVars.PopupFractions) && FixedPoint2.Abs(total) >= 1)
            total = FixedPoint2.New(MathF.Round(total.Float(), MidpointRounding.AwayFromZero));

        var coords = transform.Coordinates.GetRandomInRadius(ent.Comp.Radius, _random);
        var type = total > 0 ? ent.Comp.DamagePopupType : ent.Comp.HealPopupType;
        RaiseNetworkEvent(new SunriseLegacyDamagePopupEvent(GetNetCoordinates(coords), -total, type), session);
    }

    private void QueueDamage(ICommonSession session, Entity<SunriseDamagePopupComponent> ent,
        TransformComponent transform, DamageSpecifier delta, bool indirect)
    {
        var key = (ent.Owner, session);
        if (_pending.TryGetValue(key, out var pending) && pending.Due <= _timing.CurTime)
        {
            if (pending.Dirty)
                Flush(session, pending);
            _pending.Remove(key);
            pending = null;
        }

        // Новые попадания не отодвигают конец окна, даже при непрерывном уроне.
        var healing = FixedPoint2.Zero;
        foreach (var (type, amount) in delta.DamageDict)
        {
            if (amount <= 0)
            {
                healing -= amount;
                continue;
            }

            pending ??= StartWindow(ent);
            pending.Dirty = true;
            var totals = pending.Damage;
            totals[type] = totals.GetValueOrDefault(type) + amount;
        }

        // Пассивная регенерация не должна накапливаться до видимого лечения.
        if (healing > (indirect ? 1 : 0) && _config.GetClientCVar(session.Channel, SunriseCCVars.PopupHealing))
        {
            pending ??= StartWindow(ent);
            pending.Dirty = true;
            pending.Healing += healing;
        }

        if (pending == null || !pending.Dirty)
            return;

        _pending[key] = pending;
        var position = _transform.GetMapCoordinates(ent.Owner, transform);
        if (position.MapId != MapId.Nullspace)
            pending.Position = position;

        // Первое попадание отправляем сразу. Для очереди показываем промежуточные суммы без продления окна.
        if (_timing.CurTime >= pending.NextRefresh)
            Flush(session, pending);
    }

    private PendingDamage StartWindow(Entity<SunriseDamagePopupComponent> ent)
    {
        return new PendingDamage(GetNetEntity(ent.Owner), _timing.CurTick.Value,
            _timing.CurTime + Interval, ent.Comp.IsStructure);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var (key, pending) in _pending)
        {
            var session = key.Recipient;
            var expired = pending.Due <= _timing.CurTime;
            if (session.Status == SessionStatus.Disconnected)
            {
                _expired.Add(key);
                continue;
            }

            if (!expired && (!pending.Dirty || pending.NextRefresh > _timing.CurTime))
                continue;

            if (expired)
                _expired.Add(key);

            if (pending.Dirty && !IsDisabledByClient(session, key.Target, pending.Structure) &&
                _config.GetClientCVar(session.Channel, SunriseCCVars.EnhancedDamagePopups))
                Flush(session, pending);
            else if (!expired)
                _expired.Add(key);
        }

        foreach (var key in _expired)
            _pending.Remove(key);
        _expired.Clear();
    }

    private void Flush(ICommonSession session, PendingDamage pending)
    {
        if (!_config.GetClientCVar(session.Channel, SunriseCCVars.PopupHealing))
            pending.Healing = FixedPoint2.Zero;

        var totals = pending.Damage;
        pending.Dirty = false;
        if (totals.Count == 0 && pending.Healing == 0)
            return;

        var entries = new SunriseFloatingPopupEntry[totals.Count + (pending.Healing > 0 ? 1 : 0)];
        var index = 0;
        foreach (var (type, amount) in totals)
            entries[index++] = new SunriseFloatingPopupEntry(_styles.GetDamageStyle(type).ID, -amount, type);

        if (pending.Healing > 0)
            entries[index] = new SunriseFloatingPopupEntry("SunriseFloatingPopupHealing", pending.Healing);

        pending.NextRefresh = _timing.CurTime + RefreshInterval;
        _popups.Show(pending.Source, entries, Filter.SinglePlayer(session), pending.Position, pending.StartTick);
    }

    private bool IsDisabledByClient(ICommonSession session, EntityUid target, bool structure)
    {
        return session.Status == SessionStatus.Disconnected ||
               !_config.GetClientCVar(session.Channel, SunriseCCVars.DamageOverlayEnable) ||
               structure && !_config.GetClientCVar(session.Channel, SunriseCCVars.DamageOverlayStructures) ||
               target == session.AttachedEntity && !_config.GetClientCVar(session.Channel, SunriseCCVars.DamageOverlaySelf);
    }
}
