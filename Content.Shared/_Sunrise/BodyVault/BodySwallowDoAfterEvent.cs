using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.BodyVault;

/// <summary>
/// Моб закончил поглощать тело.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BodySwallowDoAfterEvent : SimpleDoAfterEvent;
