using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.FactionWorkshop;

[NetSerializable, Serializable]
public enum FactionWorkshopUiKey : byte
{
    Key
}

[NetSerializable, Serializable]
public sealed class FactionWorkshopBoundUserInterfaceState : BoundUserInterfaceState
{
    public int AvailablePower { get; }
    public bool UsesPower { get; }

    public FactionWorkshopBoundUserInterfaceState(int availablePower, bool usesPower)
    {
        AvailablePower = availablePower;
        UsesPower = usesPower;
    }
}

[NetSerializable, Serializable]
public sealed class FactionWorkshopCraftMessage : BoundUserInterfaceMessage
{
    public string RecipeId { get; }

    public FactionWorkshopCraftMessage(string recipeId)
    {
        RecipeId = recipeId;
    }
}

[NetSerializable, Serializable]
public sealed class FactionWorkshopDispenseMessage : BoundUserInterfaceMessage
{
}
