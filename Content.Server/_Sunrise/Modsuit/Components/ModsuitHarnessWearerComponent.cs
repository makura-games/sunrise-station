using Content.Server._Sunrise.Modsuit.Systems;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Есть у владельца костюма с работающей магнитной сбруей, чтобы она замечала выпавшие вещи.
/// </summary>
[RegisterComponent]
[Access(typeof(HarnessModsuitModuleSystem))]
public sealed partial class ModsuitHarnessWearerComponent : Component
{
    /// <summary>
    /// Модуль сбруи.
    /// </summary>
    [ViewVariables]
    public EntityUid Module;
}
