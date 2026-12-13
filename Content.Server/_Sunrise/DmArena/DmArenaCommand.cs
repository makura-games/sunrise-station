using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Toolshed;

namespace Content.Server._Sunrise.DmArena;

[ToolshedCommand(Name = "dmarena"), AdminCommand(AdminFlags.Fun)]
public sealed partial class DmArenaCommand : ToolshedCommand
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPlayerManager _players = default!;

    private DmArenaSystem Arena => GetSys<DmArenaSystem>();

    [CommandImplementation("status")]
    public string Status()
    {
        return $"enabled: {_cfg.GetCVar(SunriseCCVars.DmArenaEnabled)}\n"
               + $"combatlock: {Arena.DebugCombatLock}\n"
               + $"refill: {_cfg.GetCVar(SunriseCCVars.DmArenaRefill)}\n"
               + $"disabled items: {string.Join(", ", Arena.DebugDisabledItems)}\n"
               + $"no cooldown: {string.Join(", ", Arena.DebugNoCooldown.Select(PlayerName))}\n"
               + $"rofls: {string.Join(", ", Arena.DebugRofls.Select(PlayerName))}";
    }

    [CommandImplementation("on")]
    public void On(IInvocationContext ctx)
    {
        _cfg.SetCVar(SunriseCCVars.DmArenaEnabled, true);
        Arena.OpenManually();
        AdminLog(ctx, "on");
    }

    [CommandImplementation("off")]
    public void Off(IInvocationContext ctx)
    {
        _cfg.SetCVar(SunriseCCVars.DmArenaEnabled, false);
        AdminLog(ctx, "off");
    }

    [CommandImplementation("reset")]
    public void Reset(IInvocationContext ctx)
    {
        Arena.ResetDebug();
        Arena.RefreshLoadouts();
        AdminLog(ctx, "reset");
    }

    [CommandImplementation("combatlock")]
    public void CombatLock(IInvocationContext ctx, bool value)
    {
        Arena.DebugCombatLock = value;
        AdminLog(ctx, $"combatlock {value}");
    }

    [CommandImplementation("refill")]
    public void Refill(IInvocationContext ctx, bool value)
    {
        _cfg.SetCVar(SunriseCCVars.DmArenaRefill, value);
        AdminLog(ctx, $"refill {value}");
    }

    [CommandImplementation("item")]
    public void Item(IInvocationContext ctx, ProtoId<StartingGearPrototype> gear, bool value)
    {
        if (!Arena.IsShopItem(gear))
        {
            ctx.WriteLine(Loc.GetString("dm-arena-command-unknown-item", ("item", gear.Id)));
            return;
        }

        if (value)
            Arena.DebugDisabledItems.Remove(gear.Id);
        else
            Arena.DebugDisabledItems.Add(gear.Id);

        Arena.RefreshLoadouts();
        AdminLog(ctx, $"item {gear} {value}");
    }

    [CommandImplementation("cooldown")]
    public void Cooldown(IInvocationContext ctx, ICommonSession player, bool value)
    {
        if (value)
            Arena.DebugNoCooldown.Remove(player.UserId);
        else
            Arena.DebugNoCooldown.Add(player.UserId);

        AdminLog(ctx, $"cooldown {player.Name} {value}");
    }

    [CommandImplementation("rofls")]
    public void Rofls(IInvocationContext ctx, ICommonSession player, bool value)
    {
        if (value)
            Arena.DebugRofls.Add(player.UserId);
        else
            Arena.DebugRofls.Remove(player.UserId);

        AdminLog(ctx, $"rofls {player.Name} {value}");
    }

    private void AdminLog(IInvocationContext ctx, string action)
    {
        var who = ctx.Session?.Name ?? "server";
        _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{who} used dmarena {action}");
    }

    private string PlayerName(NetUserId id)
    {
        return _players.TryGetSessionById(id, out var session) ? session.Name : id.ToString();
    }
}
