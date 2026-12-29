using Content.Shared._Sunrise.Combat.MartialArts.Events;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

[RegisterComponent]
public sealed partial class MartialInputComponent : Component
{
    /// <summary>Подтверждённые действия от самого раннего к последнему.</summary>
    public readonly Queue<MartialActionContext> History = new();
}
