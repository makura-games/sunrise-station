using Content.Server.EUI;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Eui;

namespace Content.Server._Sunrise.DmArena;

/// <summary>
/// Серверная сторона окна магазина.
/// </summary>
public sealed partial class DmArenaKitEui(DmArenaSystem arena, EntityUid ruleEntity) : BaseEui
{
    // Серверная часть окна магазина; решения принимает DmArenaSystem

    /// <summary>
    /// Состояние магазина для игрока.
    /// </summary>
    public override EuiStateBase GetNewState()
    {
        return arena.GetLoadoutState(ruleEntity, Player.UserId);
    }

    /// <summary>
    /// Сохраняет пресет или выводит игрока на арену.
    /// </summary>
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

    /// <summary>
    /// Отправляет начальное состояние.
    /// </summary>
    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    /// <summary>
    /// Забывает окно в системе арены.
    /// </summary>
    public override void Closed()
    {
        base.Closed();
        arena.OnEuiClosed(Player, this);
    }
}
