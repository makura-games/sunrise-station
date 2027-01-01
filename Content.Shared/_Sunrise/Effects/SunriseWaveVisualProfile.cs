namespace Content.Shared._Sunrise.Effects;

/// <summary>Оформление расширяющегося кольца; радиус и скорость задаёт запускающая система.</summary>
[DataDefinition]
public sealed partial class SunriseWaveVisualProfile
{
    [DataField] public float TrailWidth = 3;
    [DataField] public float OuterGlow = 1;
    [DataField] public Color CoreColor = Color.White;
    [DataField] public Color CrestColor = Color.Cyan;
    [DataField] public Color TrailColor = Color.Blue;
    [DataField] public float Opacity = 0.88f;
    [DataField] public float ShimmerStrength = 1;
    [DataField] public float FadeStartRatio = 0.7f;
}
