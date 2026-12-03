using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Soul;

/// <summary>Завершение извлечения разума из сосуда инструментом.</summary>
[Serializable, NetSerializable]
public sealed partial class SoulReleaseDoAfterEvent : SimpleDoAfterEvent;
