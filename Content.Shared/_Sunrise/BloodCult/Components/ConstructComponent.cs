using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.BloodCult.Components;

/// <summary>Отмечает конструкт Культа Крови для общих проверок допуска и хранит его действия.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ConstructComponent : Component
{
    [DataField]
    public List<string> Actions = new();
}
