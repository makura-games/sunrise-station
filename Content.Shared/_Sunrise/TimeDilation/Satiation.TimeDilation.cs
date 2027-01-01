// ReSharper disable once CheckNamespace
namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class Satiation
{
    /// <summary>
    /// Скорость времени, уже учтённая в текущем расчёте потребности.
    /// </summary>
    [DataField]
    public float TimerSpeed = 1f;
}
