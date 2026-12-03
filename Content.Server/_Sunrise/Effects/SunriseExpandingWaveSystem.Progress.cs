using Content.Shared._Sunrise.Effects;
using Content.Shared.GameTicking;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Effects;

public sealed partial class SunriseExpandingWaveSystem
{
    [Dependency] private IGameTiming _timing = default!;

    private sealed class ManagedWave(SunriseExpandingWaveEvent start)
    {
        public readonly SunriseExpandingWaveEvent Start = start;
        public SunriseExpandingWaveProgressEvent? Progress;
        public TimeSpan LastSent;
        public uint Sequence;
        public bool Dirty;
    }

    private readonly Dictionary<uint, ManagedWave> _managed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeNetworkEvent<SunriseExpandingWaveSnapshotRequestEvent>(OnSnapshotRequested);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        foreach (var id in _managed.Keys)
            RaiseNetworkEvent(new SunriseStopExpandingWaveEvent(id));
        _managed.Clear();
    }

    private void OnAttached(PlayerAttachedEvent args) => SendSnapshot(args.Entity, args.Player);

    private void OnSnapshotRequested(SunriseExpandingWaveSnapshotRequestEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && !TerminatingOrDeleted(uid))
            SendSnapshot(uid, args.SenderSession);
    }

    private void SendSnapshot(EntityUid uid, ICommonSession player)
    {
        var map = Transform(uid).MapID;
        foreach (var wave in _managed.Values)
        {
            if (wave.Start.MapId != map)
                continue;
            RaiseNetworkEvent(wave.Start, player);
            if (wave.Progress is { } progress)
                RaiseNetworkEvent(progress, player);
        }
    }

    public override void UpdateProgress(uint waveId, MapId mapId, float completedRadius, float nextRadius)
    {
        if (!_managed.TryGetValue(waveId, out var wave) || wave.Start.MapId != mapId)
            return;
        wave.Progress = new SunriseExpandingWaveProgressEvent(waveId, mapId, ++wave.Sequence,
            completedRadius, nextRadius, _timing.CurTime);
        wave.Dirty = true;
        FlushProgress(wave);
    }

    private void FlushProgress(ManagedWave wave, bool force = false)
    {
        if (!wave.Dirty || !force && _timing.CurTime < wave.LastSent + TimeSpan.FromSeconds(0.1))
            return;
        RaiseNetworkEvent(wave.Progress!, Filter.BroadcastMap(wave.Start.MapId));
        wave.LastSent = _timing.CurTime;
        wave.Dirty = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var wave in _managed.Values)
            FlushProgress(wave);
    }
}
