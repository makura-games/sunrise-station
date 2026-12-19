using Content.Shared._Sunrise.TimeDilation;

namespace Content.Shared.DoAfter;

public abstract partial class SharedDoAfterSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
    }

    public static float GetProgress(DoAfter doAfter, TimeSpan time)
    {
        if (doAfter.Completed || doAfter.Args.Delay <= TimeSpan.Zero)
            return 1f;

        var elapsed = GetElapsedProgressTime(doAfter, doAfter.CancelledTime ?? time);
        return (float)Math.Clamp(elapsed / doAfter.Args.Delay, 0.0, 1.0);
    }

    public static TimeSpan? GetCompletionTime(DoAfter doAfter) =>
        doAfter.Completed ? doAfter.CompletedTime ?? doAfter.StartTime + doAfter.Args.Delay : null;

    private static TimeSpan GetElapsedProgressTime(DoAfter doAfter, TimeSpan time)
    {
        var elapsed = time - (doAfter.ProgressUpdateTime ?? doAfter.StartTime);
        return doAfter.ProgressAtUpdate + elapsed * doAfter.ProgressSpeed;
    }

    private static bool UpdateProgressSpeed(DoAfter doAfter, TimeSpan time, float speed)
    {
        if (doAfter.ProgressSpeed == speed)
            return false;

        // Сохраняем прогресс предыдущего отрезка, чтобы смена скорости не влияла на уже выполненную работу.
        doAfter.ProgressAtUpdate = GetElapsedProgressTime(doAfter, time);
        doAfter.ProgressUpdateTime = time;
        doAfter.ProgressSpeed = speed;
        return true;
    }

    private void ResetProgress(DoAfter doAfter)
    {
        doAfter.StartTime = GameTiming.CurTime;
        doAfter.ProgressUpdateTime = null;
        doAfter.ProgressAtUpdate = TimeSpan.Zero;
        doAfter.ProgressSpeed = _timeDilation.GetTimerSpeed(doAfter.Args.User);
        doAfter.CompletedTime = null;
    }

    private static void AdjustProgressForPause(DoAfter doAfter, TimeSpan pausedTime)
    {
        doAfter.ProgressUpdateTime += pausedTime;
        doAfter.CompletedTime += pausedTime;
    }
}
