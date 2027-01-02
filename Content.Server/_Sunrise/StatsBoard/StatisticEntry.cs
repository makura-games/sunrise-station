using Robust.Shared.Network;

namespace Content.Server._Sunrise.StatsBoard;

public sealed class StatisticEntry(string name, NetUserId userId)
{
    public string Name { get; set; } = name;
    public NetUserId FirstActor { get; set; } = userId;
    public int TotalTakeDamage { get; set; }
    public int TotalTakeHeal { get; set; }
    public int TotalInflictedDamage { get; set; }
    public int TotalInflictedHeal { get; set; }
    public int SlippedCount { get; set; }
    public int CreamedCount { get; set; }
    public int DoorEmagedCount { get; set; }
    public int ElectrocutedCount { get; set; }
    public int CuffedCount { get; set; }
    public int AbsorbedPuddleCount { get; set; }
    public int? SpentTk { get; set; }
    public int DeadCount { get; set; }
    public int HumanoidKillCount { get; set; }
    public int KilledMouseCount { get; set; }
    public TimeSpan CuffedTime { get; set; }
    public TimeSpan SpaceTime { get; set; }
    public TimeSpan SleepTime { get; set; }
    public bool IsInteractedCaptainCard { get; set; }
}