namespace Content.Server._Sunrise.StasisPods;

/// <summary>
/// Капсула стазиса: замедляет дыхание, кровоток и обмен веществ того, кто внутри.
/// Тяжелораненый не выздоравливает, но доживает до прихода врача.
/// </summary>
[RegisterComponent]
public sealed partial class StasisPodComponent : Component
{
    /// <summary>
    /// Во сколько раз замедляется всё, что происходит с телом.
    /// </summary>
    [DataField]
    public float Multiplier = 30f;
}
