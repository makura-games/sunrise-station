using Content.Shared.Trigger.Components.Effects;
using Content.Shared._Sunrise.Particles;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Particles.Components;

/// <summary>
/// Проигрывает одноразовые оркестры частиц, когда сущность получает подходящий триггер.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ParticleOnTriggerComponent : BaseXOnTriggerComponent
{
    /// <summary>Оркестры, проигрываемые при срабатывании; каждый обязан завершаться сам.</summary>
    [DataField(required: true), AutoNetworkedField]
    public List<ParticleOrchestraSpecifier> Orchestras = [];
}
