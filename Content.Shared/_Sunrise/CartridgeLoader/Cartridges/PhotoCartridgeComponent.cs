using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.CartridgeLoader.Cartridges;

/// <summary>
/// Компонент фото-картриджа для КПК
/// </summary>
[RegisterComponent]
public sealed partial class PhotoCartridgeComponent : Component
{
    public static readonly SoundSpecifier DefaultSound = new SoundPathSpecifier("/Audio/_Sunrise/camera_shot.ogg");
    public static readonly EntProtoId DefaultFlash = "PhotoFlashEffect";

    /// <summary>
    /// Звук срабатывания затвора
    /// </summary>
    [DataField]
    public SoundSpecifier Sound = DefaultSound;

    /// <summary>
    /// Эффект вспышки
    /// </summary>
    [DataField]
    public EntProtoId FlashEffect = DefaultFlash;

    /// <summary>
    /// Включена ли вспышка (пользовательская настройка)
    /// </summary>
    [DataField]
    public bool FlashEnabled = true;
}
