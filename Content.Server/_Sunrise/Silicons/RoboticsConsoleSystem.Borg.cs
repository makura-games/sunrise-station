using Content.Server._Sunrise.Silicons;
using Content.Shared._Sunrise.Silicons;
using Content.Shared.Database;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Robotics;
using Content.Shared.Robotics.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;

namespace Content.Server.Research.Systems;

public sealed partial class RoboticsConsoleSystem
{
    [Dependency] private StationAiBorgParentSystem _parents = default!;

    private bool CanCommandBorg(EntityUid console, EntityUid actor, string address, CyborgControlData data, out EntityUid borg)
    {
        borg = GetEntity(data.Chassis);
        return _lock.HasUserAccess(console, actor) && data.Timeout > _timing.CurTime &&
               TryComp<DeviceNetworkComponent>(borg, out var network) && network.Address == address &&
               HasComp<BorgTransponderComponent>(borg) &&
               (!HasComp<StationAiHeldComponent>(actor) || _parents.IsLinked(borg, actor));
    }

    private void NotifyBorgCommand(EntityUid borg, string key)
    {
        if (TryComp<BorgAiParentComponent>(borg, out var link) && _parents.IsLinked(borg, link.Parent))
            _parents.Notify(link.Parent, key, borg);
    }

    private void OnLockBorg(Entity<RoboticsConsoleComponent> ent, ref BorgLockMessage args)
    {
        TryLockBorg(ent.AsNullable(), args.Actor, args.Address);
    }

    public bool CanLockBorg(Entity<RoboticsConsoleComponent?> ent, EntityUid actor, string address, bool quiet = false)
    {
        return Resolve(ent, ref ent.Comp, false) && ent.Comp.AllowBorgControl && !_lock.IsLocked(ent.Owner) &&
               ent.Comp.Cyborgs.TryGetValue(address, out var data) &&
               CanCommandBorg(ent.Owner, actor, address, data, out var borg) &&
               !Comp<BorgTransponderComponent>(borg).DisableProof;
    }

    public bool TryLockBorg(Entity<RoboticsConsoleComponent?> ent, EntityUid actor, string address)
    {
        if (!CanLockBorg(ent, actor, address))
            return false;

        var data = ent.Comp!.Cyborgs[address];
        var borg = GetEntity(data.Chassis);
        SetBorgLocked(actor, borg, !HasComp<BorgLockdownComponent>(borg));
        data.LockedDown = HasComp<BorgLockdownComponent>(borg);
        ent.Comp.Cyborgs[address] = data;
        UpdateUserInterface((ent.Owner, ent.Comp));
        return true;
    }

    internal void SetBorgLocked(EntityUid actor, EntityUid borg, bool locked)
    {
        if (locked)
        {
            var lockdown = EnsureComp<BorgLockdownComponent>(borg);
            lockdown.LockingAi = HasComp<StationAiHeldComponent>(actor) ? actor : null;
        }
        else
        {
            RemComp<BorgLockdownComponent>(borg);
        }

        var key = locked ? "station-ai-link-lock" : "station-ai-link-unlock";
        NotifyBorgCommand(borg, key);
        _parents.Notify(borg, key, borg);
        _adminLogger.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(actor):user} set lockdown on {ToPrettyString(borg)} to {locked}");
    }
}
