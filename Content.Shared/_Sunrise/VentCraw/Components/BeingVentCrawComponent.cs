using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.VentCraw.Components;

/// <summary>Пассажир вентиляции. Возможность войти в трубу проверяется отдельно.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BeingVentCrawComponent : Component
{
    /// <summary>Держатель, которому перенаправлен ввод пассажира.</summary>
    [AutoNetworkedField]
    public EntityUid Holder;
}
