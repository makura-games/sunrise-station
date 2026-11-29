using Content.Shared._Sunrise.ClockworkCult.Systems;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Клиентская регистрация <see cref="SharedPinionDoorSystem"/>: предсказанное открытие
/// отменяется для неправедников до начала анимации.
/// </summary>
public sealed class ClientPinionDoorSystem : SharedPinionDoorSystem;
