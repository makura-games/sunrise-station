using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Photography;

/// <summary>
/// Состояние полароида: запас кадров в текущей кассете и время готовности к следующему снимку.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SunriseInstantCameraComponent : Component
{
    public const int Capacity = 10;

    [DataField, AutoNetworkedField]
    public int Remaining = Capacity;

    public TimeSpan ReadyAt;
}

/// <summary>
/// Маркер кассеты фотоплёнки для перезарядки полароида.
/// </summary>
[RegisterComponent]
public sealed partial class SunriseCameraFilmComponent : Component;

/// <summary>
/// Маркер моментального снимка, напечатанного полароидом.
/// </summary>
[RegisterComponent]
public sealed partial class SunrisePhotographComponent : Component;
