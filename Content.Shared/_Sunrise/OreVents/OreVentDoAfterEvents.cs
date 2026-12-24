using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.OreVents;

/// <summary>
/// Игрок закончил обследовать рудную жилу.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class OreVentSurveyDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Игрок закончил готовить рудную жилу к бурению.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class OreVentDrillDoAfterEvent : SimpleDoAfterEvent;
