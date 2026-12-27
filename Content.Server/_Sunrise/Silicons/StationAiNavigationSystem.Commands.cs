using Content.Server.Administration.Logs;
using Content.Server.Radio.EntitySystems;
using Content.Server.Research.Systems;
using Content.Server.Silicons.Borgs;
using Content.Shared._Sunrise.Silicons;
using Content.Shared.Database;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Silicons;

[RegisterComponent]
public sealed partial class StationAiBorgCooldownComponent : Component
{
    public TimeSpan NextDestroy;
}

public sealed partial class StationAiNavigationSystem
{
    [Dependency] private RoboticsConsoleSystem _console = default!;
    [Dependency] private BorgSystem _borgSystem = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private RadioSystem _radio = default!;

    private bool OnCooldown(EntityUid brain) =>
        TryComp<StationAiBorgCooldownComponent>(brain, out var cd) && cd.NextDestroy > _clock.CurTime;

    private void OnCommand(Entity<StationAiHeldComponent> ent, ref StationAiBorgCommandMessage args)
    {
        if (args.Actor == ent.Owner && TryGetEntity(args.Target, out var borg))
            TryCommand(ent.AsNullable(), borg.Value, args.Command);
    }

    public bool CanCommand(Entity<StationAiHeldComponent?> ent, EntityUid borg, BorgCommand command, bool quiet = false)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false) || !_mob.IsAlive(ent.Owner) ||
            TerminatingOrDeleted(borg) || EntityManager.IsQueuedForDeletion(borg) ||
            !_parents.IsLinked(borg, ent.Owner) || !TryComp<BorgTransponderComponent>(borg, out var transponder) ||
            transponder.DisableProof || !TryComp<BorgChassisComponent>(borg, out var chassis))
            return false;

        return command switch
        {
            BorgCommand.Lock => !HasComp<BorgLockdownComponent>(borg),
            BorgCommand.Release => HasComp<BorgLockdownComponent>(borg),
            BorgCommand.Disable => chassis.BrainEntity != null && transponder.NextDisable == null &&
                                   !transponder.FakeDisabled && !transponder.FakeDisabling,
            BorgCommand.Destroy => !OnCooldown(ent.Owner),
            _ => false,
        };
    }

    public bool TryCommand(Entity<StationAiHeldComponent?> ent, EntityUid borg, BorgCommand command)
    {
        if (!CanCommand(ent, borg, command))
            return false;

        switch (command)
        {
            case BorgCommand.Lock:
            case BorgCommand.Release:
                _console.SetBorgLocked(ent.Owner, borg, command == BorgCommand.Lock);
                break;
            case BorgCommand.Disable:
                _borgSystem.Disable((borg, Comp<BorgTransponderComponent>(borg), Comp<BorgChassisComponent>(borg)));
                _parents.Notify(ent.Owner, "station-ai-link-disable", borg);
                _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent.Owner):user} disabled {ToPrettyString(borg)}");
                break;
            case BorgCommand.Destroy:
                EnsureComp<StationAiBorgCooldownComponent>(ent).NextDestroy = _clock.CurTime + TimeSpan.FromSeconds(30);
                _parents.Notify(ent.Owner, "station-ai-link-destroy", borg);
                var message = Loc.GetString("robotics-console-cyborg-destroying", ("name", Name(borg)));
                _radio.SendRadioMessage(ent.Owner, message, "Science", ent.Owner);
                _adminLog.Add(LogType.Action, LogImpact.Extreme, $"{ToPrettyString(ent.Owner):user} destroyed {ToPrettyString(borg)}");
                _borgSystem.Destroy((borg, null));
                break;
        }

        Refresh(ent.Owner);
        return true;
    }
}
