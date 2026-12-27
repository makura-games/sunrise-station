using Content.Server._Sunrise.StationEvents.Systems;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking.Rules;

public abstract partial class GameRuleSystem<T> where T : IComponent
{
    // Общая защита бухты для правил, выбирающих станцию, и событий с глобальным перебором целей.
    [Dependency] private PirateStationEventProtectionSystem _sunriseEventProtection = default!;

    protected bool IsProtectedFromStationEvents(EntityUid? uid)
    {
        return _sunriseEventProtection.IsProtected(uid);
    }
}
