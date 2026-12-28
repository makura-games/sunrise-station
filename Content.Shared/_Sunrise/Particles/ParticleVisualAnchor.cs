namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Смысловая точка на спрайте сущности, к которой привязывается эмиттер частиц.
/// </summary>
public enum ParticleVisualAnchor : byte
{
    Body,

    /// <summary>Верх спрайта: голова существа или верхний край предмета.</summary>
    Head,
    Eyes,
    Mouth,
    Hands,
    Feet,
    ItemTip,
}
