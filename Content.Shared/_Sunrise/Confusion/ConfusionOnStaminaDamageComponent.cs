using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Confusion;

/// <summary>Накладывает смятение, когда оружие успешно наносит положительный урон выносливости.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ConfusionOnStaminaDamageComponent : Component
{
    /// <summary>Длительность смятения после попадания; повторные попадания обновляют её.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(10);
}
