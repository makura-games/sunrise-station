namespace Content.Shared._Sunrise.Effects;

/// <summary>Визуальные параметры импульса; урон и радиус задаёт источник механики.</summary>
[DataDefinition]
public sealed partial class SunriseEmpVisualProfile
{
    /// <summary>Ширина шлейфа.</summary>
    [DataField] public float TrailWidth = 1.6f;
    /// <summary>Скорость фронта.</summary>
    [DataField] public float Speed = 20f;
    /// <summary>Непрозрачность волны.</summary>
    [DataField] public float Opacity = 0.78f;
}
