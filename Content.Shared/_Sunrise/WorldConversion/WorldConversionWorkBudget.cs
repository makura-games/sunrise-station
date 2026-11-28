using System.Diagnostics;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>
/// Общий лимит кооперативных шагов фронта за тик; отдельная ECS-операция неделима.
/// </summary>
public sealed class WorldConversionWorkBudget(int maxSteps = 512, double milliseconds = 6)
{
    private readonly long _started = Stopwatch.GetTimestamp();
    public int SpentSteps { get; private set; }
    public double ElapsedMilliseconds => Stopwatch.GetElapsedTime(_started).TotalMilliseconds;

    public bool TrySpend()
    {
        if (SpentSteps >= maxSteps || ElapsedMilliseconds >= milliseconds)
            return false;

        SpentSteps++;
        return true;
    }
}
