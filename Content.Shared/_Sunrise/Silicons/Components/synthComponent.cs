using Robust.Shared.GameStates;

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