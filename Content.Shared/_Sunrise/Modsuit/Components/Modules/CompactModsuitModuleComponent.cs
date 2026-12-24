using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Content.Shared.Item;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который сжимает блок управления, чтобы его можно было убрать в сумку. Хранилище при этом мельчает.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(CompactModsuitModuleSystem))]
public sealed partial class CompactModsuitModuleComponent : Component
{
    /// <summary>
    /// Размер сжатого блока управления.
    /// </summary>
    [DataField]
    public ProtoId<ItemSizePrototype> Size = "Normal";

    /// <summary>
    /// Наибольший размер вещей, которые принимает хранилище сжатого блока.
    /// </summary>
    [DataField]
    public ProtoId<ItemSizePrototype> MaxItemSize = "Tiny";

    /// <summary>
    /// Размер блока управления до сжатия.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ItemSizePrototype>? OriginalSize;

    /// <summary>
    /// Наибольший размер вещей в хранилище до сжатия.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ItemSizePrototype>? OriginalMaxItemSize;
}
