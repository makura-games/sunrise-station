using Content.Shared.Chemistry.Reagent; // Sunrise edit - добавить using для списка реагентов
using Robust.Shared.Serialization;

namespace Content.Shared.MedicalScanner;

/// <summary>
/// On interacting with an entity retrieves the entity UID for use with getting the current damage of the mob.
/// </summary>
[Serializable, NetSerializable]
public sealed class HealthAnalyzerScannedUserMessage : BoundUserInterfaceMessage
{
    public HealthAnalyzerUiState State;

    public HealthAnalyzerScannedUserMessage(HealthAnalyzerUiState state)
    {
        State = state;
    }
}

/// <summary>
/// Contains the current state of a health analyzer control. Used for the health analyzer and cryo pod.
/// </summary>
[Serializable, NetSerializable]
public struct HealthAnalyzerUiState
{
    public readonly NetEntity? TargetEntity;
    public float Temperature;
    public float BloodLevel;
    public bool? ScanMode;
    public bool? Bleeding;
    public bool? Unrevivable;
    // Sunrise-Edit start - add reagents list to UI state
    /// <summary>
    /// Указывает, поддерживает ли сканер отображение списка реагентов в кровотоке.
    /// </summary>
    public bool ShowReagents;
    /// <summary>
    /// Список посторонних реагентов в кровотоке пациента (исключая эталонный состав крови).
    /// Содержит суммарные объёмы без данных ReagentData.
    /// </summary>
    public List<ReagentQuantity> Reagents = []; // Sunrise edit - передача реагентов в интерфейс анализатора
    // Sunrise-Edit start - add hunger and thirst levels to UI state
    public float? HungerLevel;
    public float? ThirstLevel;
    // Sunrise-Edit end

    public HealthAnalyzerUiState() {}

    public HealthAnalyzerUiState(
        NetEntity? targetEntity,
        float temperature,
        float bloodLevel,
        bool? scanMode,
        bool? bleeding,
        bool? unrevivable,
        float? hungerLevel = null,
        float? thirstLevel = null,
        List<ReagentQuantity>? reagents = null)
    {
        TargetEntity = targetEntity;
        Temperature = temperature;
        BloodLevel = bloodLevel;
        ScanMode = scanMode;
        Bleeding = bleeding;
        Unrevivable = unrevivable;
        Reagents = reagents ?? []; // Sunrise edit - сохранение реагентов в состоянии интерфейса
        // Sunrise-Edit start - assign hunger and thirst
        HungerLevel = hungerLevel;
        ThirstLevel = thirstLevel;
        // Sunrise-Edit end
    }
}
