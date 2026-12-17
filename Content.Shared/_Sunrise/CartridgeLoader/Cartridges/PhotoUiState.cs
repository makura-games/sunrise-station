using Content.Shared._Sunrise.Photography;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.CartridgeLoader.Cartridges;

/// <summary>
/// Состояние UI фото-картриджа
/// </summary>
[Serializable, NetSerializable]
public sealed class PhotoUiState : BoundUserInterfaceState
{
    /// <summary>
    /// Список фотографий в галерее
    /// </summary>
    public List<PhotoEntry> Photos { get; }

    /// <summary>
    /// Статус камеры (готовность к съемке)
    /// </summary>
    public bool CameraReady { get; }

    public readonly int Capacity;

    /// <summary>
    /// Включена ли вспышка
    /// </summary>
    public bool FlashEnabled { get; }

    /// <summary>
    /// Сообщение об ошибке (если есть)
    /// </summary>
    public string? ErrorMessage { get; }

    public PhotoUiState(
        List<PhotoEntry> photos,
        int capacity,
        bool cameraReady,
        bool flashEnabled,
        string? errorMessage = null)
    {
        Photos = photos;
        Capacity = capacity;
        CameraReady = cameraReady;
        FlashEnabled = flashEnabled;
        ErrorMessage = errorMessage;
    }
}
