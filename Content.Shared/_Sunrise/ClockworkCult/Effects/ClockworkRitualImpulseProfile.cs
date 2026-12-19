namespace Content.Shared._Sunrise.ClockworkCult.Effects;

/// <summary>Профиль импульса камеры и мирового шейдера для стадии ритуала.</summary>
[DataDefinition]
public sealed partial class ClockworkRitualImpulseProfile
{
    /// <summary>Амплитуда тряски камеры.</summary>
    [DataField] public float CameraAmplitude;
    /// <summary>Длительность тряски в секундах.</summary>
    [DataField] public float CameraDurationSeconds;
    /// <summary>Сила импульса шейдера; ноль отключает импульс.</summary>
    [DataField] public float ShaderIntensity;
    /// <summary>Длительность импульса шейдера в секундах.</summary>
    [DataField] public float ShaderDurationSeconds;
}
