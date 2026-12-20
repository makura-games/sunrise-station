namespace Content.Shared.Movement.Events;

/// <summary>
/// Raised to try and get any tile friction modifiers for a particular body.
/// </summary>
[ByRefEvent]
public struct TileFrictionEvent
{
    public float Modifier;

    // Sunrise added start - учитываем течение времени после ограничения трения
    /// <summary>Множитель времени, действующий на линейное и угловое затухание.</summary>
    public float TimeScale;
    // Sunrise added end

    public TileFrictionEvent(float modifier)
    {
        // TODO: If something ever uses different angular and linear modifiers, split this into two modifiers
        Modifier = modifier;
        TimeScale = 1f; // Sunrise added - обычная скорость времени
    }
}
