using System.Text;
using Content.Shared.Cargo.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Localization;

namespace Content.Server._Sunrise.StatsBoard;

public sealed partial class StatsBoardSystem
{
    /// <summary>
    /// Информация в табло конца раунда.
    /// </summary>
    public string GetRoundStats()
    {
        var sb = new StringBuilder();
        var totalSlipped = 0;
        var totalCreampied = 0;
        var totalDamage = 0;
        var totalHeal = 0;
        var totalDoorEmaged = 0;
        var maxSlippedCount = 0;
        var maxDeadCount = 0;
        var maxSpeciesCount = 0;
        var maxDoorEmagedCount = 0;
        var totalKilledMice = 0;
        var totalAbsorbedPuddle = 0;
        var maxKillsMice = 0;
        var totalCaptainCardInteracted = 0;
        var totalElectrocutedCount = 0;
        var totalSleepTime = TimeSpan.Zero;
        var minSpentTk = int.MaxValue;
        var maxHumKillCount = 0;
        var totalCuffedCount = 0;
        var maxTakeDamage = 0;
        var maxInflictedHeal = 0;
        var maxInflictedDamage = 0;
        var maxPuddleAbsorb = 0;
        var maxCuffedTime = TimeSpan.Zero;
        var maxSpaceTime = TimeSpan.Zero;
        var maxSleepTime = TimeSpan.Zero;
        string? mostPopularSpecies = null;
        var roundSpecies = new Dictionary<string, int>();
        EntityUid? mostSlippedCharacter = null;
        EntityUid? mostDeadCharacter = null;
        EntityUid? mostDoorEmagedCharacter = null;
        EntityUid? mostKillsMiceCharacter = null;
        EntityUid? playerWithMinSpentTk = null;
        EntityUid? playerWithMaxHumKills = null;
        EntityUid? playerWithMaxDamage = null;
        EntityUid? playerWithLongestCuffedTime = null;
        EntityUid? playerWithLongestSpaceTime = null;
        EntityUid? playerWithLongestSleepTime = null;
        EntityUid? playerWithMostInflictedHeal = null;
        EntityUid? playerWithMostInflictedDamage = null;
        EntityUid? playerWithMostPuddleAbsorb = null;

        foreach (var (uid, data) in _statisticEntries)
        {
            if (_humanoidQuery.TryComp(uid, out var humanoidProfile) &&
                ProtoMan.TryIndex(humanoidProfile.Species, out var speciesProto))
            {
                var speciesName = speciesProto.Name;
                roundSpecies[speciesName] = roundSpecies.GetValueOrDefault(speciesName) + 1;
            }

            totalDoorEmaged += data.DoorEmagedCount;
            totalSlipped += data.SlippedCount;
            totalCreampied += data.CreamedCount;
            totalDamage += data.TotalTakeDamage;
            totalHeal += data.TotalTakeHeal;
            totalCuffedCount += data.CuffedCount;
            totalKilledMice += data.KilledMouseCount;
            totalSleepTime += data.SleepTime;
            totalAbsorbedPuddle += data.AbsorbedPuddleCount;
            totalElectrocutedCount += data.ElectrocutedCount;

            UpdateMax(ref maxSlippedCount, data.SlippedCount, uid, ref mostSlippedCharacter);
            UpdateMax(ref maxDoorEmagedCount, data.DoorEmagedCount, uid, ref mostDoorEmagedCharacter);
            UpdateMax(ref maxDeadCount, data.DeadCount, uid, ref mostDeadCharacter);
            UpdateMax(ref maxKillsMice, data.KilledMouseCount, uid, ref mostKillsMiceCharacter);
            UpdateMax(ref maxHumKillCount, data.HumanoidKillCount, uid, ref playerWithMaxHumKills);
            UpdateMax(ref maxTakeDamage, data.TotalTakeDamage, uid, ref playerWithMaxDamage);
            UpdateMax(ref maxInflictedHeal, data.TotalInflictedHeal, uid, ref playerWithMostInflictedHeal);
            UpdateMax(ref maxInflictedDamage, data.TotalInflictedDamage, uid, ref playerWithMostInflictedDamage);
            UpdateMax(ref maxPuddleAbsorb, data.AbsorbedPuddleCount, uid, ref playerWithMostPuddleAbsorb);
            UpdateMax(ref maxCuffedTime, data.CuffedTime, uid, ref playerWithLongestCuffedTime);
            UpdateMax(ref maxSpaceTime, data.SpaceTime, uid, ref playerWithLongestSpaceTime);
            UpdateMax(ref maxSleepTime, data.SleepTime, uid, ref playerWithLongestSleepTime);

            if (data.IsInteractedCaptainCard)
                totalCaptainCardInteracted++;

            if (data.SpentTk is { } spentTk && spentTk < minSpentTk)
            {
                minSpentTk = spentTk;
                playerWithMinSpentTk = uid;
            }
        }

        AppendLoc(sb, "statsentry-species-entry-name");
        foreach (var (species, count) in roundSpecies)
        {
            if (count > maxSpeciesCount)
            {
                maxSpeciesCount = count;
                mostPopularSpecies = species;
            }

            AppendLoc(sb, "statsentry-species-entry", ("name", Loc.GetString(species)), ("count", count));
        }

        if (mostPopularSpecies != null)
            AppendLoc(sb, "statsentry-mst-pop-species", ("name", Loc.GetString(mostPopularSpecies)));

        StationBankAccountComponent? bank = null;
        var stationQuery = EntityQueryEnumerator<StationDataComponent>();
        while (stationQuery.MoveNext(out var stationUid, out _))
        {
            if (TryComp<StationBankAccountComponent>(stationUid, out bank))
                break;
        }

        if (bank != null)
        {
            var totalBalance = 0;
            foreach (var balance in bank.Accounts.Values)
                totalBalance += balance;

            AppendLoc(sb, "statsentry-bank-balance-total", ("balance", totalBalance));
            foreach (var (account, balance) in bank.Accounts)
            {
                var accountName = ProtoMan.TryIndex(account, out var accountProto)
                    ? Loc.GetString(accountProto.Name)
                    : account.Id;
                AppendLoc(sb, "statsentry-bank-balance-account", ("account", accountName), ("balance", balance));
            }
        }

        if (_firstMurder.victim is { } murderVictim)
        {
            var (victimName, victimUsername) = GetPlayerDisplay(murderVictim);
            AppendLoc(sb, "statsentry-firth-murder", ("name", victimName), ("username", victimUsername));
            AppendLoc(sb, "statsentry-firth-murder-time", ("time", FormatTime(_firstMurder.time)));
            if (_firstMurder.killer is { } killer)
            {
                var (killerName, killerUsername) = GetPlayerDisplay(killer);
                AppendLoc(sb, "statsentry-firth-murder-killer", ("name", killerName), ("username", killerUsername));
            }
            else
            {
                AppendLoc(sb, "statsentry-firth-murder-killer-none");
            }
        }

        if (totalSlipped >= 1)
            AppendLoc(sb, "statsentry-total-slipped", ("count", totalSlipped));

        if (mostSlippedCharacter is { } mostSlipped && maxSlippedCount > 1)
        {
            var (name, username) = GetPlayerDisplay(mostSlipped);
            AppendLoc(sb, "statsentry-most-slipped", ("name", name), ("username", username), ("count", maxSlippedCount));
        }

        if (totalCreampied >= 1)
            AppendLoc(sb, "statsentry-total-creampied", ("total", totalCreampied));

        if (mostDeadCharacter is { } mostDead && maxDeadCount > 1)
        {
            var (name, username) = GetPlayerDisplay(mostDead);
            AppendLoc(sb, "statsentry-most-dead", ("name", name), ("username", username), ("count", maxDeadCount));
        }

        if (totalDoorEmaged >= 1)
            AppendLoc(sb, "statsentry-total-door-emaged", ("count", totalDoorEmaged));

        if (mostDoorEmagedCharacter is { } mostDoorEmaged)
        {
            var (name, username) = GetPlayerDisplay(mostDoorEmaged);
            AppendLoc(sb, "statsentry-most-door-emaged-character", ("name", name), ("username", username), ("count", maxDoorEmagedCount));
        }

        if (_jointCreated >= 1)
            AppendLoc(sb, "statsentry-joint-created", ("count", _jointCreated));

        if (totalKilledMice >= 1)
            AppendLoc(sb, "statsentry-total-killed-mice", ("count", totalKilledMice));

        if (mostKillsMiceCharacter is { } mostKillsMice && maxKillsMice > 1)
        {
            var (name, username) = GetPlayerDisplay(mostKillsMice);
            AppendLoc(sb, "statsentry-most-kills-mice-character", ("name", name), ("username", username), ("count", maxKillsMice));
        }

        if (_hamsterKiller is { } hamsterKiller)
        {
            var (name, username) = GetPlayerDisplay(hamsterKiller);
            AppendLoc(sb, "statsentry-hamster-killer", ("name", name), ("username", username));
        }

        if (totalCuffedCount >= 1)
            AppendLoc(sb, "statsentry-total-cuffed-count", ("count", totalCuffedCount));

        if (playerWithLongestCuffedTime is { } longestCuffed)
        {
            var (name, username) = GetPlayerDisplay(longestCuffed);
            AppendLoc(sb, "statsentry-player-with-longest-cuffed-time", ("name", name), ("username", username), ("time", FormatTime(maxCuffedTime)));
        }

        if (totalSleepTime > TimeSpan.Zero)
            AppendLoc(sb, "statsentry-total-sleep-time", ("time", FormatTime(totalSleepTime)));

        if (playerWithLongestSleepTime is { } longestSleep)
        {
            var (name, username) = GetPlayerDisplay(longestSleep);
            AppendLoc(sb, "statsentry-player-with-longest-sleep-time", ("name", name), ("username", username));
            AppendLoc(sb, "statsentry-player-with-longest-sleep-time-time", ("time", FormatTime(maxSleepTime)));
        }

        if (playerWithLongestSpaceTime is { } longestSpace)
        {
            var (name, username) = GetPlayerDisplay(longestSpace);
            AppendLoc(sb, "statsentry-player-with-longest-space-time", ("name", name), ("username", username), ("time", FormatTime(maxSpaceTime)));
        }

        if (_clownCuffed.clown is { } clown && _clownCuffed.time is { } clownTime)
        {
            var (name, username) = GetPlayerDisplay(clown);
            AppendLoc(sb, "statsentry-clown-cuffed", ("name", name), ("username", username), ("time", FormatTime(clownTime)));
        }

        if (totalHeal >= 1)
            AppendLoc(sb, "statsentry-total-heal", ("count", totalHeal));

        if (playerWithMostInflictedHeal is { } mostInflictedHeal)
        {
            var (name, username) = GetPlayerDisplay(mostInflictedHeal);
            AppendLoc(sb, "statsentry-player-with-most-infected-heal", ("name", name), ("username", username), ("count", maxInflictedHeal));
        }

        if (totalDamage >= 1)
            AppendLoc(sb, "statsentry-total-damage", ("count", totalDamage));

        if (playerWithMostInflictedDamage is { } mostInflictedDamage)
        {
            var (name, username) = GetPlayerDisplay(mostInflictedDamage);
            AppendLoc(sb, "statsentry-player-with-most-infected-damage", ("name", name), ("username", username), ("count", maxInflictedDamage));
        }

        if (playerWithMinSpentTk is { } minSpentTkPlayer)
        {
            var (name, username) = GetPlayerDisplay(minSpentTkPlayer);
            AppendLoc(sb, "statsentry-player-with-min-spent-tk", ("name", name), ("username", username), ("count", minSpentTk));
        }

        if (playerWithMaxHumKills is { } maxHumKillsPlayer && maxHumKillCount > 1)
        {
            var (name, username) = GetPlayerDisplay(maxHumKillsPlayer);
            AppendLoc(sb, "statsentry-player-with-max-hum-kills", ("name", name), ("username", username));
            AppendLoc(sb, "statsentry-player-with-max-hum-kills-count", ("count", maxHumKillCount));
        }

        if (playerWithMaxDamage is { } maxDamagePlayer)
        {
            var (name, username) = GetPlayerDisplay(maxDamagePlayer);
            AppendLoc(sb, "statsentry-player-with-max-damage", ("name", name), ("username", username), ("count", maxTakeDamage));
        }

        if (totalAbsorbedPuddle >= 1)
            AppendLoc(sb, "statsentry-total-absorbed-puddle", ("count", totalAbsorbedPuddle));

        if (playerWithMostPuddleAbsorb is { } mostPuddleAbsorb && maxPuddleAbsorb > 1)
        {
            var (name, username) = GetPlayerDisplay(mostPuddleAbsorb);
            AppendLoc(sb, "statsentry-player-with-most-puddle-absorb", ("name", name), ("username", username), ("count", maxPuddleAbsorb));
        }

        if (totalCaptainCardInteracted >= 1)
            AppendLoc(sb, "statsentry-total-captain-card-interacted", ("count", totalCaptainCardInteracted));

        if (totalElectrocutedCount >= 1)
            AppendLoc(sb, "statsentry-total-electrocuted-count", ("count", totalElectrocutedCount));

        return sb.ToString();
    }

    private static void UpdateMax<T>(ref T max, T value, EntityUid uid, ref EntityUid? current)
        where T : IComparable<T>
    {
        if (value.CompareTo(max) <= 0)
            return;

        max = value;
        current = uid;
    }

    private (string Name, string Username) GetPlayerDisplay(EntityUid uid)
    {
        var username = TryGetUsername(uid);
        var name = TryGetName(uid);
        return (name, username != null ? $" ([color=gray]{username}[/color])" : string.Empty);
    }

    private static string FormatTime(TimeSpan time) => $"{(int) time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";

    private void AppendLoc(StringBuilder sb, string key, params (string, object)[] args)
    {
        sb.Append(args.Length == 0 ? Loc.GetString(key) : Loc.GetString(key, args));
        sb.Append('\n');
    }
}
