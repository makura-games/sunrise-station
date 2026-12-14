using Content.Shared.Mech;

namespace Content.Shared._Sunrise.Mech;

/// <summary>
/// Компонент-маркер для мехов, анимация гусениц которых проигрывается только при движении.
/// </summary>
[RegisterComponent]
public sealed partial class MechTrackAnimationComponent : Component
{
    /// <summary>
    /// Слой спрайта, анимация которого зависит от движения меха.
    /// </summary>
    [DataField]
    public MechVisualLayers Layer = MechVisualLayers.Base;

    /// <summary>
    /// Минимальная линейная скорость для запуска анимации гусениц.
    /// </summary>
    [DataField]
    public float MinSpeed = 0.05f;
}
