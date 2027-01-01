using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Alert;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Modsuit.Systems;

/// <summary>
/// Оповещение о заряде включённого костюма. Живёт только на клиенте, чтобы не пересылать заряд по сети.
/// </summary>
public sealed partial class ModsuitSystem
{
    private const float AlertUpdateInterval = 0.5f;
    private const int MaxChargeSeverity = 10;

    private static readonly ProtoId<AlertPrototype> ChargeAlert = "SunriseModsuitCharge";

    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IPlayerManager _player = default!;

    private float _nextAlertUpdate;

    private void InitializeAlerts()
    {
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnPlayerDetached);
    }

    private void OnPlayerDetached(LocalPlayerDetachedEvent args)
    {
        _alerts.ClearAlert(args.Entity, ChargeAlert);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _nextAlertUpdate -= frameTime;
        if (_nextAlertUpdate > 0f)
            return;

        _nextAlertUpdate = AlertUpdateInterval;

        if (_player.LocalEntity is { } player)
            UpdateChargeAlert(player);
    }

    private void UpdateChargeAlert(EntityUid player)
    {
        var query = EntityQueryEnumerator<ModsuitComponent>();
        while (query.MoveNext(out var uid, out var modsuit))
        {
            if (modsuit.Wearer != player || modsuit.State != ModsuitState.Active)
                continue;

            // Нулевой уровень значит, что заряда нет совсем, поэтому остаток округляется вверх.
            var severity = (short) MathF.Ceiling(GetChargeLevel((uid, modsuit)) * MaxChargeSeverity);
            _alerts.ShowAlert(player, ChargeAlert, severity);
            return;
        }

        _alerts.ClearAlert(player, ChargeAlert);
    }
}
