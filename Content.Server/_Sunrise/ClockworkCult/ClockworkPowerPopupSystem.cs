using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.GameTicking;
using Content.Server._Sunrise.Popups;
using Content.Shared._Sunrise.Popups;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult;

/// <summary>
/// Показывает культистам прирост энергии над источниками, объединяя пассивные начисления за две секунды.
/// </summary>
public sealed partial class ClockworkPowerPopupSystem : EntitySystem
{
    [Dependency] private ClockworkCultRuleSystem _rule = default!;
    [Dependency] private SunriseFloatingPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    private static readonly TimeSpan PopupInterval = TimeSpan.FromSeconds(2);

    private readonly Dictionary<EntityUid, (int Amount, TimeSpan Due)> _pending = new();
    private readonly List<EntityUid> _finished = new();
    private ClockworkCultRuleComponent? _pendingRule;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(ClockworkPowerPulseSystem));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());
    }

    /// <summary>
    /// Накапливает уведомление пассивного источника, не задерживая само начисление энергии.
    /// </summary>
    public void QueuePopup(EntityUid source, int amount, ClockworkCultRuleComponent rule)
    {
        if (amount <= 0)
            return;

        if (_pendingRule != rule)
        {
            Clear();
            _pendingRule = rule;
        }

        if (_pending.TryGetValue(source, out var pending))
            _pending[source] = (pending.Amount + amount, pending.Due);
        else
            _pending[source] = (amount, _timing.CurTime + PopupInterval);
    }

    /// <summary>
    /// Немедленно показывает золотую плашку только культистам в области видимости источника.
    /// </summary>
    public void ShowPopup(EntityUid source, int amount)
    {
        if (amount <= 0 || TerminatingOrDeleted(source) || EntityManager.IsQueuedForDeletion(source))
            return;

        var filter = Filter.Pvs(source, entityManager: EntityManager)
            .RemoveWhereAttachedEntity(uid => !_cultistQuery.HasComponent(uid));
        _popup.Show(source, [new SunriseFloatingPopupEntry("SunriseFloatingPopupClockworkPower", amount)], filter);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pendingRule == null)
            return;

        if (_rule.GetRule() != _pendingRule)
        {
            Clear();
            return;
        }

        foreach (var (source, pending) in _pending)
        {
            if (TerminatingOrDeleted(source) || EntityManager.IsQueuedForDeletion(source))
            {
                _finished.Add(source);
                continue;
            }

            if (_timing.CurTime < pending.Due)
                continue;

            ShowPopup(source, pending.Amount);
            _finished.Add(source);
        }

        foreach (var source in _finished)
            _pending.Remove(source);
        _finished.Clear();
        if (_pending.Count == 0)
            _pendingRule = null;
    }

    private void Clear()
    {
        _pending.Clear();
        _finished.Clear();
        _pendingRule = null;
    }
}
