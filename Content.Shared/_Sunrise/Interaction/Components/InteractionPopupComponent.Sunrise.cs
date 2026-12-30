using Robust.Shared.GameObjects;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Interaction.Components;

public sealed partial class InteractionPopupComponent
{
    /// <summary>Явное значение переопределяет поведение базового прототипа независимо от текста сообщения.</summary>
    [DataField]
    public bool? CountsAsHug;
}
