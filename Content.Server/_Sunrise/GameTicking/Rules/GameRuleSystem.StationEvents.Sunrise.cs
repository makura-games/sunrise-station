using Content.Server._Sunrise.StationEvents.Systems;
using Content.Server._Sunrise.FleshCult.Events;
using Content.Server.StationEvents.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking.Rules;

public abstract partial class GameRuleSystem<T> where T : IComponent
{
    // Грид NonStation исключается только из спавна аномалий и животных через вентиляцию.
    [Dependency] private PirateStationEventProtectionSystem _sunriseEventProtection = default!;

    protected bool IsProtectedFromStationEvents(EntityUid? uid)
    {
        if (typeof(T) != typeof(AnomalySpawnRuleComponent) &&
            typeof(T) != typeof(VentCrittersRuleComponent) &&
            typeof(T) != typeof(VentHordeRuleComponent) &&
            typeof(T) != typeof(VentFleshWormsRuleComponent))
            return false;

        return _sunriseEventProtection.IsProtected(uid);
    }
}
