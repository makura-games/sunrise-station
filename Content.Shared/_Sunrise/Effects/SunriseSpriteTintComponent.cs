using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Effects;

/// <summary>Безопасный визуальный оттенок окружения без ограничений действий.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SunriseSpriteTintComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    public Color? OriginalColor;
}

/// <summary>Сохраняет заданный цвет света при повторном включении лампы.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SunriseLightColorComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}
