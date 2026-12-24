using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Shelters;

/// <summary>
/// Капсула с постройкой готова раскрыться.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class LayoutCapsuleDoAfterEvent : SimpleDoAfterEvent;
