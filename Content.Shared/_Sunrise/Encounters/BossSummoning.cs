using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Encounters;

/// <summary>
/// Ключи внешнего вида вещи, которая вызывает босса.
/// </summary>
[Serializable, NetSerializable]
public enum BossSummonVisuals : byte
{
    /// <summary>
    /// Вызванный босс сейчас жив.
    /// </summary>
    Active,
}

/// <summary>
/// Игрок достаточно долго касался вещи, чтобы из неё появился босс.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BossSummonDoAfterEvent : SimpleDoAfterEvent;
