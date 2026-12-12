using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Trigger.TriggerOnReflected;

/// <summary>
/// Запускает триггер, когда сущность отражает снаряд или луч.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TriggerOnReflectedComponent : BaseTriggerOnXComponent;
