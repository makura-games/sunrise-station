using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.VentCraw;

[RegisterComponent]
public sealed partial class VentCrawlerComponent : Component
{
    /// <summary>Длительность входа в вентиляцию в секундах.</summary>
    [DataField]
    public float EnterDelay = 2.5f;

    /// <summary>Одежда, выдавшая способность. Врождённая способность при снятии одежды сохраняется.</summary>
    public EntityUid? Clothing;
}

[Serializable, NetSerializable]
public sealed partial class EnterVentDoAfterEvent : SimpleDoAfterEvent
{
}
