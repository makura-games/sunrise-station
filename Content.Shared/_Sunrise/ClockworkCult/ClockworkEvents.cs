using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Событие DoAfter при обращении души у Алтаря Доверия.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkConvertDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при вскрытии крышки APC шестернёй интеграции (этап 1).
/// </summary>
[Serializable, NetSerializable]
public sealed partial class OpenApcCoverCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при установке шестерни интеграции в открытый APC (этап 2).
/// </summary>
[Serializable, NetSerializable]
public sealed partial class InstallIntegrationCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при извлечении шестерни интеграции из APC.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class PryIntegrationCogDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при заводе и активации неактивного когскараба.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class WindUpCogscarabDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при установке небесной детали в Сердце Ратвара.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class InstallHeartPartDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при захвате души во вместилище души.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SoulVesselCaptureDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при изгнании души из вместилища с помощью Библии.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SoulVesselExorcismDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Событие DoAfter при ремонте заводного голема листами латуни.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkGolemHealDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Локальное событие, вызываемое при успешном пробуждении Ратвара на станции.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkRatvarSummonedEvent(EntityCoordinates Coordinates);

/// <summary>
/// Локальное событие запроса, пробудился ли Ратвар и активна ли финальная стадия.
/// </summary>
[ByRefEvent]
public record struct IsRatvarRisenEvent(bool HasRisen);

/// <summary>
/// Фаза мирового шейдера Заводного культа на клиенте.
/// </summary>
[Serializable, NetSerializable]
public enum ClockworkWorldShaderPhase : byte
{
    None = 0,
    Impending = 1,
    Presence = 2,
    Climax = 3,
}

/// <summary>
/// Сетевое событие управления мировым шейдером нагнетания, присутствия и кульминации Ратвара.
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkApocalypseOverlayEvent : EntityEventArgs
{
    public ClockworkWorldShaderPhase Phase { get; }
    public float Elapsed { get; }
    public float Duration { get; }
    public float FlashPeakOffset { get; }
    public bool Breaching { get; }

    public ClockworkApocalypseOverlayEvent(
        ClockworkWorldShaderPhase phase,
        float elapsed = 0f,
        float duration = 0f,
        float flashPeakOffset = 8.5f,
        bool breaching = false)
    {
        Phase = phase;
        Elapsed = elapsed;
        Duration = duration;
        FlashPeakOffset = flashPeakOffset;
        Breaching = breaching;
    }
}

/// <summary>
/// Сетевое событие короткого шейдерного импульса (механический сбой/удар волны), не зависящего от ScreenShakeIntensity.
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkShaderImpulseEvent : EntityEventArgs
{
    public float Intensity { get; }
    public float Duration { get; }

    public ClockworkShaderImpulseEvent(float intensity, float duration)
    {
        Intensity = intensity;
        Duration = duration;
    }
}

/// <summary>
/// Сетевое событие плавной затухающей дрожи камеры через GetEyeOffsetEvent (отключается при ReducedMotion).
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkCameraShakeEvent : EntityEventArgs
{
    public float Amplitude { get; }
    public float Duration { get; }

    public ClockworkCameraShakeEvent(float amplitude, float duration)
    {
        Amplitude = amplitude;
        Duration = duration;
    }
}
