using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Trigger.TriggerOnActionPerformed;

/// <summary>
/// Запускает триггер после успешного выполнения действия, на котором висит компонент.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TriggerOnActionPerformedComponent : BaseTriggerOnXComponent;
