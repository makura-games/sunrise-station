using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который добавляет ряды ячеек в хранилище блока управления.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(StorageModsuitModuleSystem))]
public sealed partial class StorageModsuitModuleComponent : Component
{
    /// <summary>
    /// Сколько рядов добавляет модуль.
    /// </summary>
    [DataField]
    public int Rows = 2;

    /// <summary>
    /// Дополнительные ряды, пока в гнездо модуля вставлено ядро.
    /// </summary>
    [DataField]
    public int RowsWithCore;
}
