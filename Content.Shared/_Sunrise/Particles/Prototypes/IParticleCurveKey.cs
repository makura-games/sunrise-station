
namespace Content.Shared._Sunrise.Particles.Prototypes;

/// <summary>
/// Ключ кривой по времени жизни. Время нормализовано: 0 — рождение, 1 — смерть.
/// </summary>
/// <remarks>
/// Между ключами значение интерполируется линейно, до первого и после последнего ключа держится их значение.
/// Ключи должны идти по возрастанию времени.
/// </remarks>
public interface IParticleCurveKey<out T>
{
    /// <summary>Момент жизни от 0 до 1.</summary>
    float Time { get; }

    /// <summary>Значение кривой в этот момент.</summary>
    T Value { get; }
}
