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

[Serializable, NetSerializable]
public sealed class SynthScreenBoundUserInterfaceState(List<string> screenList) : BoundUserInterfaceState
{
    public readonly List<string> ScreenList = screenList;
}

[Serializable, NetSerializable]
public sealed class SynthScreenPrototypeSelectedMessage(string selectedId) : BoundUserInterfaceMessage
{
    public readonly string SelectedId = selectedId;
}

public sealed partial class SynthChangeScreenActionEvent : InstantActionEvent
{
}

[Serializable, NetSerializable]
public sealed class SynthScreenBoundUserInterfaceState : BoundUserInterfaceState // класс обертка чтоб линтер не ругался(
{
    public List<string> ScreenList;
    public SynthScreenBoundUserInterfaceState(List<string> screenList)
    {
        ScreenList = screenList;
    }
}