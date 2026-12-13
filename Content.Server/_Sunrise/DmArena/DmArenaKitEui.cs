using Content.Server.EUI;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Eui;

namespace Content.Server._Sunrise.DmArena;

public sealed partial class DmArenaKitEui(DmArenaSystem arena, EntityUid ruleEntity) : BaseEui
{
    public override EuiStateBase GetNewState()
    {
        return arena.GetLoadoutState(ruleEntity, Player.UserId);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is not DmArenaKitMessage kit)
            return;

        if (kit.Save)
            arena.SavePreset(ruleEntity, Player.UserId, kit.Items);
        else if (arena.TrySpawnPlayer(Player, ruleEntity, kit.Items))
        {
            Close();
            return;
        }

        StateDirty();
    }

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        arena.OnEuiClosed(Player, this);
    }
}
