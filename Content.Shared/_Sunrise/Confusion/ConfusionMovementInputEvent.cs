using System.Numerics;

namespace Content.Shared._Sunrise.Confusion;

/// <summary>
/// Изменяет желаемое движение до поворота относительно грида и применения ускорения.
/// Нулевой ввод должен оставаться нулевым; скорость движения сохраняется.
/// </summary>
[ByRefEvent]
public record struct ConfusionMovementInputEvent(Vector2 Movement, float Speed);
