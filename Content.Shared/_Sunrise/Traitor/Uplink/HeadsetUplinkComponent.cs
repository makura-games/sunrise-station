using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Traitor.Uplink;

/// <summary>
/// Компонент гарнитуры, в которую встроен скрытый аплинк Синдиката, активируемый кодовой фразой.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HeadsetUplinkComponent : Component
{
    /// <summary>
    /// Кодовая фраза, при произнесении которой в надетой гарнитуре переключается блокировка и интерфейс аплинка.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Codephrase = string.Empty;

    /// <summary>
    /// Разблокирован ли аплинк в гарнитуре. Если true — при надевании гарнитуры интерфейс откроется автоматически.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsUnlocked;
}

/// <summary>
/// Маркер-компонент на персонаже, означающий, что на нём надета гарнитура со встроенным аплинком.
/// </summary>
[RegisterComponent]
public sealed partial class WearingHeadsetUplinkComponent : Component
{
    /// <summary>
    /// Сущность надетой гарнитуры с аплинком.
    /// </summary>
    [DataField]
    public EntityUid Headset;
}
