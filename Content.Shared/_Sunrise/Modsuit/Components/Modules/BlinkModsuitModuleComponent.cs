using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который мгновенно переносит владельца в видимую точку.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(BlinkModsuitModuleSystem))]
public sealed partial class BlinkModsuitModuleComponent : Component
{
    /// <summary>
    /// Наибольшая дальность скачка в тайлах.
    /// </summary>
    [DataField]
    public float Range = 7f;

    /// <summary>
    /// Эффект в точке, откуда исчез владелец.
    /// </summary>
    [DataField]
    public EntProtoId? SourceEffect = "TeleportEffectSource";

    /// <summary>
    /// Эффект в точке, где владелец появился.
    /// </summary>
    [DataField]
    public EntProtoId? TargetEffect = "TeleportEffectTarget";
}
