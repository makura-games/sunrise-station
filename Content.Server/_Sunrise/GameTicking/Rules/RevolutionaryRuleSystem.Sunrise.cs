using Content.Server._Sunrise.StationMetrics;
using Content.Server.Revolutionary.Components;
using Content.Shared.AlertLevel;
using Content.Shared.Mobs.Components;
using Content.Shared.Revolutionary.Components;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Namespace не соответствует структуре папок.
namespace Content.Server.GameTicking.Rules;

public sealed partial class RevolutionaryRuleSystem
{
    private const int SunriseLoudRevMinCount = 4;
    private const int SunriseLoudRevSharePercent = 15;

    [Dependency] private AlertLevelSystem _sunriseAlertLevel = default!;

    private static readonly ProtoId<AlertLevelPrototype> EpsilonAlertLevel = "Epsilon";

    private void InitializeSunriseLoudCheck()
    {
        SubscribeLocalEvent<CheckAntagLoudEvent>(OnSunriseCheckAntagLoud);
    }

    private void OnSunriseCheckAntagLoud(ref CheckAntagLoudEvent args)
    {
        if (args.IsLoud || !HasComp<RevolutionaryComponent>(args.Entity))
            return;

        // Революция считается громкой, если убит хотя бы один глава или восставших достаточно много.
        var commandQuery = EntityQueryEnumerator<CommandStaffComponent, MobStateComponent>();
        while (commandQuery.MoveNext(out var cmdUid, out _, out var cmdMobState))
        {
            if (_mobState.IsDead(cmdUid, cmdMobState))
            {
                args.IsLoud = true;
                return;
            }
        }

        var aliveRevs = 0;
        var revQuery = EntityQueryEnumerator<RevolutionaryComponent, MobStateComponent>();
        while (revQuery.MoveNext(out var revUid, out _, out var revMobState))
        {
            if (_mobState.IsAlive(revUid, revMobState))
                aliveRevs++;
        }

        var totalPlayers = _player.PlayerCount;
        if (aliveRevs >= SunriseLoudRevMinCount &&
            totalPlayers > 0 &&
            aliveRevs * 100 >= totalPlayers * SunriseLoudRevSharePercent)
        {
            args.IsLoud = true;
        }
    }

    private void HandleSunriseCommandLoss()
    {
        foreach (var station in _stationSystem.GetStations())
        {
            _sunriseAlertLevel.SetLevel(station, EpsilonAlertLevel, true, true, true);
        }

        _roundEnd.EndRound();
    }
}
