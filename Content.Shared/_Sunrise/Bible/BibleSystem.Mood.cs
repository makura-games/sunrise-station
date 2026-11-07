using Content.Shared._Sunrise.Mood;

namespace Content.Shared.Bible;

/// <summary>
/// Вызывается при успешном благословении/ударе Библией капеллана.
/// </summary>
[ByRefEvent]
public readonly record struct SunriseBibleUsedEvent(EntityUid Target);

public sealed partial class BibleSystem
{
    private void OnSunriseBibleUsed(EntityUid target)
    {
        if (_net.IsClient)
            return;

        RaiseLocalEvent(target, new MoodEffectEvent("GotBlessed"));

        var ev = new SunriseBibleUsedEvent(target);
        RaiseLocalEvent(target, ref ev);
    }
}
