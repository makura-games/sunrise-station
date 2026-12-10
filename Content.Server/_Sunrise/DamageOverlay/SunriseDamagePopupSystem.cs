using Content.Server.Destructible;
using Content.Server._Sunrise.Popups;
using Content.Shared._Sunrise.DamageOverlay;
using Content.Shared._Sunrise.Popups;
using Content.Shared.Damage;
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
    [Dependency] private SunriseFloatingPopupSystem _popups = default!;
    [Dependency] private SunriseFloatingPopupStyleSystem _styles = default!;
    [Dependency] private ISharedPlayerManager _player = default!;

    private readonly HashSet<ICommonSession> _disabledSessions = [];
    private readonly Dictionary<ICommonSession, DamageOverlaySettings> _playerSettings = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SunriseDamagePopupComponent, DamageChangedEvent>(OnDamageChange,
            before: [typeof(DestructibleSystem)]);
        SubscribeNetworkEvent<DamageOverlayOptionEvent>(OnDamageOverlayOption);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => CleanUp());
    }

    private void CleanUp()
    {
        _disabledSessions.Clear();
        _playerSettings.Clear();
    }

    private void OnDamageOverlayOption(DamageOverlayOptionEvent ev, EntitySessionEventArgs args)
    {
        if (ev.Enabled)
            _disabledSessions.Remove(args.SenderSession);
        else
            _disabledSessions.Add(args.SenderSession);

        _playerSettings[args.SenderSession] = new DamageOverlaySettings(ev.SelfEnabled, ev.StructuresEnabled);
    }

    private void OnDamageChange(Entity<SunriseDamagePopupComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } damageDelta)
            return;

        ICommonSession? targetSession = null;
        _player.TryGetSessionByEntity(ent, out targetSession);

        ICommonSession? originSession = null;
        if (args.Origin is { } origin && !_player.TryGetSessionByEntity(origin, out originSession))
        {
            // Для оружия получателем остаётся игрок, которому принадлежит родительская сущность.
            _player.TryGetSessionByEntity(Transform(origin).ParentUid, out originSession);
        }

        if (targetSession == null && originSession == null)
            return;

        var recipients = Filter.Empty();
        if (targetSession != null && !IsDisabledByClient(targetSession, ent))
            recipients.AddPlayer(targetSession);

        if (originSession != null && originSession != targetSession && !IsDisabledByClient(originSession, ent))
            recipients.AddPlayer(originSession);

        if (recipients.Count > 0)
            ShowPopup(ent, damageDelta, recipients);
    }

    private void ShowPopup(Entity<SunriseDamagePopupComponent> ent, DamageSpecifier damageDelta, Filter recipients)
    {
        var entries = new List<SunriseFloatingPopupEntry>(damageDelta.DamageDict.Count + 1);
        var healing = FixedPoint2.Zero;
        foreach (var (type, amount) in damageDelta.DamageDict)
        {
            if (amount > FixedPoint2.Zero)
                entries.Add(new SunriseFloatingPopupEntry(_styles.GetDamageStyle(type).ID, -amount, type));
            else if (amount < FixedPoint2.Zero)
                healing -= amount;
        }

        // Мелкая регенерация скрывается отдельно, не поглощая урон других типов.
        if (healing > 1)
            entries.Add(new SunriseFloatingPopupEntry("SunriseFloatingPopupHealing", healing));

        if (entries.Count > 0)
            _popups.Show(ent, entries.ToArray(), recipients);
    }

    private bool IsDisabledByClient(ICommonSession session, Entity<SunriseDamagePopupComponent> target)
    {
        if (_disabledSessions.Contains(session))
            return true;

        if (_playerSettings.TryGetValue(session, out var playerSettings))
        {
            if (target.Comp.IsStructure && !playerSettings.StructureDamage)
                return true;

            if (target == session.AttachedEntity && !playerSettings.SelfDamage)
                return true;
        }

        return false;
    }

    private readonly record struct DamageOverlaySettings(bool SelfDamage, bool StructureDamage);
}
