// ReSharper disable once CheckNamespace
namespace Content.Shared.EntityEffects.Effects.StatusEffects;

public sealed partial class ModifyKnockdown
{
    /// <summary>Применяет принудительное сбивание через SharedStunSystem.</summary>
    [DataField]
    public bool Force;
}
