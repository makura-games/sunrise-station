using Content.Shared.Body.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Body.Systems;

/// <summary>
/// Хранит переиспользуемый буфер обновления для безопасного обхода кровотока без мутации перечислителя.
/// </summary>
public sealed partial class BloodstreamSystem
{
    private readonly List<Entity<BloodstreamComponent>> _toUpdate = new();
}
