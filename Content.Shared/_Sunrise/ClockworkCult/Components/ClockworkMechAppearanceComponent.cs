using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Спрайты модели меха после обращения Ратваром.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkMechAppearanceComponent : Component
{
    [DataField]
    public SpriteSpecifier.Rsi? BaseState;

    [DataField]
    public SpriteSpecifier.Rsi? OpenState;

    /// <summary>Латунный оттенок штатных состояний модели без отдельных заводных спрайтов.</summary>
    [DataField]
    public Color FallbackTint = Color.FromHex("#D9B34C");

    /// <summary>Облик фазирования для моделей с соответствующей анимацией SS13.</summary>
    [DataField]
    public SpriteSpecifier.Rsi? PhaseState;
}
