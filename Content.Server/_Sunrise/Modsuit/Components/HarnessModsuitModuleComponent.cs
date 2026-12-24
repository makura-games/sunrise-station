using Content.Server._Sunrise.Modsuit.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль, который возвращает выпавшее из рук оружие на крепление костюма.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(HarnessModsuitModuleSystem))]
public sealed partial class HarnessModsuitModuleComponent : Component
{
    /// <summary>
    /// Какие вещи притягивает сбруя.
    /// </summary>
    [DataField(required: true)]
    public EntityWhitelist Whitelist = default!;

    /// <summary>
    /// Слот инвентаря, в который возвращается вещь.
    /// </summary>
    [DataField]
    public string Slot = "suitstorage";

    /// <summary>
    /// Время между падением вещи и её возвратом.
    /// </summary>
    [DataField]
    public TimeSpan ReturnDelay = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Насколько далеко от владельца может лежать вещь.
    /// </summary>
    [DataField]
    public float Range = 1.5f;

    /// <summary>
    /// Расход заряда костюма на один возврат в джоулях.
    /// </summary>
    [DataField]
    public float ReturnCost = 3.6f;

    /// <summary>
    /// Выпавшая вещь.
    /// </summary>
    [ViewVariables]
    public EntityUid? DroppedItem;

    /// <summary>
    /// Время возврата вещи.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReturnTime;
}
