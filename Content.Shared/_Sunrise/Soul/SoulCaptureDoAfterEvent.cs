using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Soul;

/// <summary>Завершение захвата разума в сосуд.</summary>
[Serializable, NetSerializable]
public sealed partial class SoulCaptureDoAfterEvent : SimpleDoAfterEvent;
