using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Shared.GameTicking;

namespace Content.Server._Sunrise.ClockworkCult;

/// <summary>
/// Собирает пассивные импульсы производителей и один раз обновляет энергию и мастерские в конце тика.
/// Расход энергии через публичный API правила остаётся синхронным.
/// </summary>
public sealed partial class ClockworkPowerPulseSystem : EntitySystem
{
    [Dependency] private ClockworkCultRuleSystem _rule = default!;
    [Dependency] private ClockworkPowerPopupSystem _powerPopup = default!;
    private ClockworkCultRuleComponent? _pendingRule;
    private int _pendingPower;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(HeartOfRatvarSystem));
        UpdatesAfter.Add(typeof(HeraldsBeaconSystem));
        UpdatesAfter.Add(typeof(IntegrationCogSystem));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());
    }

    public void QueuePower(int amount, EntityUid source)
    {
        var rule = _rule.GetRule();
        if (rule == null)
            return;
        if (_pendingRule != rule)
        {
            Clear();
            _pendingRule = rule;
        }
        _pendingPower += amount;
        _powerPopup.QueuePopup(source, amount, rule);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var rule = _pendingRule;
        var power = _pendingPower;
        Clear();
        if (power != 0 && rule != null && _rule.GetRule() == rule)
            _rule.AdjustClockworkPower(power, rule);
    }

    private void Clear()
    {
        _pendingRule = null;
        _pendingPower = 0;
    }
}
