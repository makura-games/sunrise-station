using Robust.Shared.Utility;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Спрайты модели меха после обращения Ратваром.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkMechAppearanceComponent : Component
{
    /// <summary>Прототип прикреплённого к корпусу эффекта первичного обращения.</summary>
    [DataField]
    public EntProtoId ConversionEffect = "SunriseClockworkMechConvertEffect";

    [DataField]
    public SpriteSpecifier.Rsi? BaseState;

    [DataField]
    public SpriteSpecifier.Rsi? OpenState;

    /// <summary>Латунный оттенок штатных состояний модели без отдельных заводных спрайтов.</summary>
    [DataField]
    public Color FallbackTint = Color.FromHex("#D9B34C");

}

[Serializable, NetSerializable]
public enum ClockworkMechVisuals : byte
{
    ConversionTime,
}
