using Content.Client.Eui;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._Sunrise.DmArena;

/// <summary>
/// Клиентская сторона окна магазина.
/// </summary>
[UsedImplicitly]
public sealed class DmArenaKitEui : BaseEui
{
    private readonly DmArenaKitWindow _window = new();

    /// <summary>
    /// Создаёт окно один раз; его закрытие отправляет серверу CloseEuiMessage.
    /// </summary>
    public DmArenaKitEui()
    {
        _window.OnSubmit += (items, save) => SendMessage(new DmArenaKitMessage(items, save));
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
    }

    /// <summary>
    /// Открывает окно.
    /// </summary>
    public override void Opened()
    {
        _window.OpenCentered();
    }

    /// <summary>
    /// Закрывает окно.
    /// </summary>
    public override void Closed()
    {
        _window.Close();
    }

    /// <summary>
    /// Передаёт состояние магазина в окно.
    /// </summary>
    public override void HandleState(EuiStateBase state)
    {
        if (state is DmArenaKitEuiState kit)
            _window.SetState(kit);
    }
}
