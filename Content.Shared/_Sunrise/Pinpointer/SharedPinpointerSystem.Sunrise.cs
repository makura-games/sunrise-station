using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Pinpointer;

public abstract partial class SharedPinpointerSystem
{
    protected static void SetCoordinateTarget(PinpointerComponent pointer, EntityCoordinates coordinates, string? name)
    {
        pointer.PreviousTargetName = pointer.TargetName;
        pointer.CoordinateTarget = coordinates;
        pointer.TargetName = name;
    }

    private static void ClearCoordinateTarget(PinpointerComponent pointer)
    {
        if (pointer.CoordinateTarget == null)
            return;

        pointer.CoordinateTarget = null;
        pointer.TargetName = pointer.PreviousTargetName;
        pointer.PreviousTargetName = null;
    }
}
