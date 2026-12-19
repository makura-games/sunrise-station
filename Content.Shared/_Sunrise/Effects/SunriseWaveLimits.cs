namespace Content.Shared._Sunrise.Effects;

/// <summary>Общие численные ограничения протокола расширяющейся волны.</summary>
public static class SunriseWaveLimits
{
    public const float MinimumRadius = 0.05f;
    public const float MinimumRenderedRadius = 0.1f;
    public const float MinimumRenderedOuterGlow = 0.1f;
    public const float MinimumSpeed = 0.1f;
    public const float MinimumTrailWidth = 0.1f;
    public const float MinimumOuterGlow = 0.05f;
    public const float MaximumFadeStartRatio = 0.99f;
}
