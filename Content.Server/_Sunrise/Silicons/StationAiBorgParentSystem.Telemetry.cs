using Content.Server.Chat.Managers;
using Content.Server.Pinpointer;
using Content.Server.Silicons.Borgs;
using Content.Shared._Sunrise.Silicons;
using Content.Shared.Chat;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.StationAi;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Silicons;

public sealed partial class StationAiBorgParentSystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private NavMapSystem _map = default!;
    [Dependency] private BorgSystem _borg = default!;

    internal void Notify(EntityUid recipient, string key, EntityUid target, string detail = "")
    {
        if (!TryComp<ActorComponent>(recipient, out var actor))
            return;

        var message = Loc.GetString(key, ("name", Name(target)), ("detail", detail));
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", FormattedMessage.EscapeText(message)));
        if (key == "station-ai-link-new")
        {
            var label = Loc.GetString("station-ai-track");
            wrapped += $" [cmdlink=\"{label}\" command=\"sunrise_ai_track {GetNetEntity(target)}\" /]";
        }

        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped,
            target, false, actor.PlayerSession.Channel, colorOverride: Color.LightSkyBlue);
    }

    private float Charge(EntityUid borg) => _cell.TryGetBatteryFromSlot(borg, out var cell)
        ? _battery.GetChargeLevel(cell.Value.AsNullable())
        : 0f;

    private bool CameraPowered(EntityUid borg, BorgTransponderComponent transmitter) =>
        TryComp<BorgChassisComponent>(borg, out var chassis) && _borg.HasReportedBrain(chassis, transmitter) &&
        Charge(borg) > 0;

    public bool CanUseCamera(EntityUid borg) =>
        TryComp<BorgTransponderComponent>(borg, out var transmitter) && _mob.IsAlive(borg) && CameraPowered(borg, transmitter) &&
        TryComp<StationAiVisionComponent>(borg, out var camera) && camera.Enabled;

    public BorgTelemetry GetTelemetry(EntityUid borg, BorgChassisComponent chassis, BorgTransponderComponent transmitter,
        bool canJump, bool canTrack)
    {
        var hasBrain = _borg.HasReportedBrain(chassis, transmitter);
        var area = FormattedMessage.RemoveMarkupPermissive(_map.GetNearestBeaconString(borg, onlyName: true));
        var active = chassis.SelectedModule is { } module && Exists(module) ? Name(module) : string.Empty;
        return new BorgTelemetry(
            Math.Clamp((int) MathF.Round(_borg.CalcHP(borg) * 100), 0, 100),
            (int) MathF.Ceiling(Charge(borg) * 100),
            transmitter.Name, active, area, hasBrain && HasComp<ActorComponent>(borg) && _mob.IsAlive(borg),
            canJump, canTrack, _borg.IsReportedLocked(borg, transmitter), !transmitter.DisableProof,
            _borg.CanDisableBorg(chassis, transmitter), hasBrain, chassis.ModuleCount);
    }
}
