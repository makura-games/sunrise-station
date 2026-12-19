using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Trigger.TriggerOnArtifactActivated;

/// <summary>
/// Запускает триггер после успешной активации ксеноартефакта.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TriggerOnArtifactActivatedComponent : BaseTriggerOnXComponent;
