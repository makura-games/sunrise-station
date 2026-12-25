using Robust.Shared.Serialization;
 
namespace Content.Shared._Sunrise.InteractionsPanel;

/// <summary>
/// Сетевой запрос на открытие панели взаимодействий с выбранной целью.
/// </summary>
[Serializable, NetSerializable]
public sealed class OpenInteractionsPanelEvent(NetEntity target) : EntityEventArgs
{
    public NetEntity Target = target;
}
