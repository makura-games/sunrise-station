using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который показывает владельцу живых существ вокруг, в том числе за стенами.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SonarModsuitModuleComponent : Component
{
    /// <summary>
    /// Радиус действия в тайлах.
    /// </summary>
    [DataField]
    public float Range = 12f;

    /// <summary>
    /// Сколько держатся отметки.
    /// </summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Цвет отметок.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#FF6B5E");

    /// <summary>
    /// Радиус отметки в тайлах.
    /// </summary>
    [DataField]
    public float MarkRadius = 0.45f;

    /// <summary>
    /// Звук импульса. Его слышат все вокруг.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Machines/sonar-ping.ogg");
}
