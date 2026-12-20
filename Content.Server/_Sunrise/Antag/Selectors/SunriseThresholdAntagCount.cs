using Content.Server.Antag.Selectors;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Antag.Selectors;

/// <summary>После достижения порога добавляет одного антагониста за каждую полную группу игроков.</summary>
public sealed partial class SunriseThresholdAntagCount : AntagCountSelector
{
    [DataField(required: true)]
    public int MinimumPlayers;

    [DataField(required: true)]
    public int InitialCount;

    public override int GetTargetAntagCount(IRobustRandom random, int playerCount)
    {
        return playerCount < MinimumPlayers ? 0 : InitialCount + (playerCount - MinimumPlayers) / Math.Max(1, PlayerRatio);
    }
}
