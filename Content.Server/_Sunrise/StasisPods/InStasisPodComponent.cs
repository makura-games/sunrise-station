namespace Content.Server._Sunrise.StasisPods;

/// <summary>
/// Тело лежит в капсуле стазиса.
/// </summary>
[RegisterComponent, Access(typeof(StasisPodSystem))]
public sealed partial class InStasisPodComponent : Component
{
    /// <summary>
    /// Множитель капсулы, <see cref="StasisPodComponent.Multiplier"/>.
    /// </summary>
    [ViewVariables]
    public float Multiplier = 1f;
}
