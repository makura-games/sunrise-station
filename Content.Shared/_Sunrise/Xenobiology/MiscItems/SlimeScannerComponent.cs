using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Xenobiology.MiscItems;

[RegisterComponent, NetworkedComponent]
public sealed partial class SlimeScannerComponent : Component
{
    /// <summary>
    /// Сканируемый слайм.
    /// </summary>
    [ViewVariables]
    public EntityUid? ScannedSlime;

    /// <summary>
    /// Пользователь открытого окна анализатора.
    /// </summary>
    [ViewVariables]
    public EntityUid? User;

    /// <summary>
    /// Время следующего обновления данных окна.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextUpdate;
}

[Serializable, NetSerializable]
public enum SlimeScannerUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class SlimeScannerScannedUserMessage : BoundUserInterfaceMessage
{
    public SlimeScannerUiState? State;

    public SlimeScannerScannedUserMessage(SlimeScannerUiState? state)
    {
        State = state;
    }
}

[Serializable, NetSerializable]
public sealed class SlimeScannerUiState
{
    public NetEntity Target;
    public string Name = string.Empty;
    public string Kind = string.Empty;
    public string Color = "#FFFFFF";
    public string Extract = string.Empty;
    public float HealthPercent;
    public float Nutrition;
    public float MaxNutrition;
    public float BaseMutationChance;
    public float MutationModifier;
    public float MutationChance;
    public float SplitRemainingSeconds;
    public int Tier;
    public int ExtractCount;
    public bool CanSplit;
    public List<SlimeScannerMutationData> PossibleMutations = new();
}

[Serializable, NetSerializable]
public sealed class SlimeScannerMutationData
{
    public string Name = string.Empty;
    public string Color = "#FFFFFF";
    public int Tier;
    public bool IsDefault;
}

public sealed partial class ConsoleMsgToScannerEvent : InstantActionEvent
{
    public EntityUid User;
    public EntityUid Target;

    public ConsoleMsgToScannerEvent(EntityUid user, EntityUid target)
    {
        User = user;
        Target = target;
    }
}

[Serializable, NetSerializable]
public sealed class SlimeScannerSoundMessage : EntityEventArgs
{
    public NetEntity Owner;
    public NetEntity User;
}
