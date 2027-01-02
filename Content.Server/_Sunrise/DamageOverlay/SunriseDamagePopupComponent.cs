using Content.Shared.Popups;

namespace Content.Server._Sunrise.DamageOverlay;

[RegisterComponent, Access(typeof(SunriseDamagePopupSystem))]
public sealed partial class SunriseDamagePopupComponent : Component
{
    /// <summary>
    /// Тип обычного уведомления об уроне.
    /// </summary>
    [DataField]
    public PopupType DamagePopupType = PopupType.MediumCautionFloating;

    /// <summary>
    /// Тип обычного уведомления о лечении.
    /// </summary>
    [DataField]
    public PopupType HealPopupType = PopupType.LargeGreen;

    /// <summary>
    /// Радиус случайного смещения обычного уведомления.
    /// </summary>
    [DataField]
    public float Radius = 0.5f;

    /// <summary>
    /// Применять настройку показа урона по структурам к этой сущности.
    /// </summary>
    [DataField]
    public bool IsStructure;
}
