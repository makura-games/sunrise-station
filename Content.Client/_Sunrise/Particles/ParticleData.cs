using System.Numerics;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Одна живая частица. Класс, чтобы экземпляры можно было переиспользовать из пула.
/// </summary>
public sealed class ParticleData
{
    /// <summary>
    /// Смещение от эмиттера в экранных координатах: X — вправо, Y — вверх.
    /// Вся симуляция идёт в этом пространстве.
    /// </summary>
    public Vector2 LocalOffset;

    /// <summary>Мировая позиция в момент появления, от неё рисуются частицы мирового пространства.</summary>
    public Vector2 SpawnOrigin;

    /// <summary>Скорость в экранных координатах.</summary>
    public Vector2 Velocity;

    /// <summary>Последнее ненулевое направление скорости, нужно кривой скорости с нулевыми участками.</summary>
    public Vector2 Direction;

    /// <summary>Возраст в секундах.</summary>
    public float Age;

    /// <summary>Время жизни в секундах, по его истечении частица умирает.</summary>
    public float Lifetime = 1f;

    /// <summary>Скорость в момент появления, от неё считается кривая скорости.</summary>
    public float SpawnSpeed;

    /// <summary>Интенсивность эмиттера в момент появления, масштабирует размер частицы.</summary>
    public float SpawnIntensity = 1f;

    /// <summary>Поворот в радианах.</summary>
    public float Rotation;

    /// <summary>Скорость вращения в радианах в секунду.</summary>
    public float RotationSpeed;

    /// <summary>Случайный разброс размера, выбранный при появлении.</summary>
    public float SizeMultiplier = 1f;

    /// <summary>Сдвиг в поле шума, чтобы частицы дрожали по-разному.</summary>
    public Vector2 NoiseOffset;

    /// <summary>Доля прожитого времени жизни от 0 до 1.</summary>
    public float AgeRatio => Lifetime > 0f ? Math.Clamp(Age / Lifetime, 0f, 1f) : 1f;

    /// <summary>
    /// Возвращает поля к значениям по умолчанию перед повторным использованием из пула.
    /// </summary>
    public void Reset()
    {
        LocalOffset = default;
        SpawnOrigin = default;
        Velocity = default;
        Direction = default;
        Age = 0f;
        Lifetime = 1f;
        SpawnSpeed = 0f;
        SpawnIntensity = 1f;
        Rotation = 0f;
        RotationSpeed = 0f;
        SizeMultiplier = 1f;
        NoiseOffset = default;
    }
}
