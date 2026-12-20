using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Завершение действия по устранению клина оружия.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class GunJamClearDoAfterEvent : SimpleDoAfterEvent;
