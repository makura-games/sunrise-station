using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Modsuit;

/// <summary>
/// Интерфейсы блока управления.
/// </summary>
[Serializable, NetSerializable]
public enum ModsuitUiKey : byte
{
    /// <summary>
    /// Панель управления с ячейками модулей.
    /// </summary>
    Panel,

    /// <summary>
    /// Круговое меню быстрого выбора модуля.
    /// </summary>
    QuickMenu,
}

/// <summary>
/// Ячейки питания костюма.
/// </summary>
[Serializable, NetSerializable]
public enum ModsuitPowerSlot : byte
{
    /// <summary>
    /// Ядро в блоке управления.
    /// </summary>
    Core,

    /// <summary>
    /// Батарейка в ядре.
    /// </summary>
    Cell,
}

/// <summary>
/// Разложить или сложить одну деталь.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitTogglePartMessage(string slot) : BoundUserInterfaceMessage
{
    public readonly string Slot = slot;
}

/// <summary>
/// Разложить или сложить все детали.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitToggleDeployMessage : BoundUserInterfaceMessage;

/// <summary>
/// Включить или выключить костюм.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitToggleActiveMessage : BoundUserInterfaceMessage;

/// <summary>
/// Вставить предмет из руки в ячейку питания или извлечь его оттуда.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitPowerSlotMessage(ModsuitPowerSlot slot) : BoundUserInterfaceMessage
{
    public readonly ModsuitPowerSlot Slot = slot;
}

/// <summary>
/// Установить модуль из активной руки.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitInstallModuleMessage : BoundUserInterfaceMessage;

/// <summary>
/// Извлечь модуль.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitEjectModuleMessage(NetEntity module) : BoundUserInterfaceMessage
{
    public readonly NetEntity Module = module;
}

/// <summary>
/// Включить, выключить или применить модуль.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitActivateModuleMessage(NetEntity module) : BoundUserInterfaceMessage
{
    public readonly NetEntity Module = module;
}

/// <summary>
/// Вынести модуль на панель действий или убрать с неё.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitPinModuleMessage(NetEntity module) : BoundUserInterfaceMessage
{
    public readonly NetEntity Module = module;
}
