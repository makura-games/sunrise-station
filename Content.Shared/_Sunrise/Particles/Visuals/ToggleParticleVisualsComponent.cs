using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Держит оркестр частиц включённым, пока переключаемый предмет активирован.
/// </summary>
[RegisterComponent]
public sealed partial class ToggleParticleVisualsComponent : Component
{
    [DataField(required: true)]
    public ProtoId<ParticleOrchestraPrototype> Orchestra;

    /// <summary>Слой предмета, по непрозрачным пикселям которого определяется точка эмиссии на земле.</summary>
    [DataField]
    public string? SpriteLayer;

    /// <summary>Запасное смещение, если подходящий визуальный слой отсутствует.</summary>
    [DataField]
    public Vector2 FallbackOffset = new(0f, 0.25f);

    /// <summary>Подъём точки эмиссии над центром слоя вверх по экрану: например, к кончику пламени.</summary>
    [DataField]
    public float Lift = 0.09375f;
}
