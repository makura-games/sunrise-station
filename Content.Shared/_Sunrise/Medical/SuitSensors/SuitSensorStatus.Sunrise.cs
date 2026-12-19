namespace Content.Shared.Medical.SuitSensors;

public partial struct SuitSensorStatus
{
    /// <summary>
    ///     Имя получено из ID-карты владельца, а не является локализованной заглушкой для неизвестного.
    ///     Используется для отделения действительно известных имён от случаев, когда владелец не определён.
    /// </summary>
    public bool HasKnownName;
}
