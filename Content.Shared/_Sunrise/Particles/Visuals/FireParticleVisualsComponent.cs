using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Настраивает частицы огня сущности и включает их для всегда горячих объектов.
/// </summary>
[RegisterComponent]
public sealed partial class FireParticleVisualsComponent : Component
{
    /// <summary>Оркестр вместо стандартного огня с дымом.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? Orchestra;

    /// <summary>Смещение источника частиц от центра спрайта в его локальных координатах.</summary>
    [DataField]
    public Vector2 Offset;

    /// <summary>Занимает ли источник частиц всю видимую область спрайта.</summary>
    [DataField]
    public bool FillSprite = true;
}
