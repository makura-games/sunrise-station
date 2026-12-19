// ReSharper disable once CheckNamespace
namespace Content.Shared.EntityEffects.Effects.Transform;

public sealed partial class Emp
{
    /// <summary>Передаёт инициатора эффекта в события ЭМИ и предсказанный звук.</summary>
    [DataField]
    public bool UseUserAsOrigin;
}
