using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Effects;

/// <summary>Короткий полноэкранный импульс с параметрами произвольного шейдера.</summary>
[Serializable, NetSerializable]
public sealed class SunriseScreenPulseEvent(string shader, float duration, Dictionary<string, float> parameters) : EntityEventArgs
{
    public readonly string Shader = shader;
    public readonly float Duration = duration;
    public readonly Dictionary<string, float> Parameters = parameters;
}

/// <summary>Плавная затухающая дрожь камеры с учётом настроек доступности.</summary>
[Serializable, NetSerializable]
public sealed class SunriseCameraShakeEvent(float amplitude, float duration) : EntityEventArgs
{
    public float Amplitude { get; } = amplitude;
    public float Duration { get; } = duration;
}
