using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер латунного окаменения неверного при прохождении финальной волны конвертации Ратвара:
/// обездвиживает, лишает речи и синхронизирует золотисто-латунный оттенок спрайта.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ClockworkBrassPetrifiedComponent : Component
{
    /// <summary>
    /// Золотисто-латунный оттенок окаменевшей статуи.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color TintColor = Color.FromHex("#D4A43A");

}
