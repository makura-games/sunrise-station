using Content.Shared.Popups;

namespace Content.Server._Sunrise.DamageOverlay;

[RegisterComponent, Access(typeof(SunriseDamagePopupSystem))]
public sealed partial class SunriseDamagePopupComponent : Component
{
    /// <summary>
    /// Устаревшее оформление: сохраняется для загрузки существующих прототипов и карт.
    /// Плашки используют стили типов урона.
    /// </summary>
    [DataField]
    public PopupType DamagePopupType = PopupType.MediumCautionFloating;

    /// <summary>
    /// Устаревшее оформление: сохраняется для совместимости данных. Используется стиль лечения.
    /// </summary>
    [DataField]
    public PopupType HealPopupType = PopupType.LargeGreen;

    /// <summary>
    /// Устаревший разброс: сохраняется для совместимости данных. Плашки выстраиваются над источником.
    /// </summary>
    [DataField]
    public float Radius = 0.5f;

    /// <summary>
    /// Применять настройку показа урона по структурам к этой сущности.
    /// </summary>
    [DataField]
    public bool IsStructure;
}
