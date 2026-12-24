using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Запускает триггер, когда владелец костюма применяет модуль. Он же становится пользователем триггера.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TriggerOnModsuitModuleUseComponent : BaseTriggerOnXComponent;
