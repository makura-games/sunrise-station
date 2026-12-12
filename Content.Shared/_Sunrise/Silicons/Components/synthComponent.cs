using Robust.Shared.GameStates;
using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared.Synth.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class SynthComponent : Component
{
}

[Serializable, NetSerializable]
public enum SynthScreenUiKey : byte
{
    Key
}

// Оставили только этот вариант класса (снизу)
[Serializable, NetSerializable]
public sealed class SynthScreenBoundUserInterfaceState : BoundUserInterfaceState
{
    public List<string> ScreenList;
    
    public SynthScreenBoundUserInterfaceState(List<string> screenList)
    {
        ScreenList = screenList;
    }
}

[Serializable, NetSerializable]
public sealed class SynthScreenPrototypeSelectedMessage(string selectedId) : BoundUserInterfaceMessage
{
    public readonly string SelectedId = selectedId;
}

public sealed partial class SynthChangeScreenActionEvent : InstantActionEvent
{
}