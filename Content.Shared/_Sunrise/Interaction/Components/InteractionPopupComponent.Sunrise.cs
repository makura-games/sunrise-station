using Robust.Shared.GameObjects;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Interaction.Components;

public sealed partial class InteractionPopupComponent
{
    /// <summary>Считается ли успешное взаимодействие объятием независимо от текста сообщения.</summary>
    [DataField]
    public bool CountsAsHug;
}
