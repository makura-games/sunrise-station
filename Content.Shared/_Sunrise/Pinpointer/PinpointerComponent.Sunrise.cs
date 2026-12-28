using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Pinpointer;

public sealed partial class PinpointerComponent
{
    /// <summary>Серверная цель на гриде. Клиенту передаются угол и расстояние.</summary>
    public EntityCoordinates? CoordinateTarget;

    /// <summary>Название цели до временного наведения на точку.</summary>
    public string? PreviousTargetName;
}
