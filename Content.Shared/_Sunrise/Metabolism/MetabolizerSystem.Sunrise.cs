using Content.Shared.Body.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Metabolism;

/// <summary>
/// Хранит переиспользуемый буфер обновления для безопасного обхода метаболайзеров без мутации перечислителя.
/// </summary>
public sealed partial class MetabolizerSystem
{
    private readonly List<Entity<MetabolizerComponent>> _toUpdate = new();
}
