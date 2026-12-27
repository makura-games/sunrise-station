using Content.Shared._Sunrise.Effects;
using Robust.Client.Graphics;
using Robust.Client.Timing;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Effects;

public sealed partial class SunriseShockWaveSystem : EntitySystem
{
    private static readonly TimeSpan FreshSnapshotAge = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan MaxStartShift = TimeSpan.FromSeconds(0.5);

    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private readonly Dictionary<EntityUid, LocalWave> _localWaves = new();
    private SunriseShockWaveOverlay _overlay = default!;

    internal Dictionary<EntityUid, LocalWave>.ValueCollection LocalWaves => _localWaves.Values;

    internal sealed class LocalWave(EntityCoordinates coordinates, SunriseShockWaveComponent wave)
    {
        public EntityCoordinates Coordinates = coordinates;
        public readonly float Radius = wave.Radius;
        public readonly float Strength = wave.Strength;
        public readonly float Duration = wave.Duration;
        public readonly TimeSpan ServerStart = wave.StartTime;
        public float Elapsed;
        public bool Started;
        public bool SourceExpired;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseShockWaveComponent, ComponentStartup>(OnWaveReceived);
        SubscribeLocalEvent<SunriseShockWaveComponent, ComponentShutdown>(OnWaveShutdown);
        _overlay = new SunriseShockWaveOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _overlay.Dispose();
        _localWaves.Clear();
        base.Shutdown();
    }

    private void OnWaveReceived(Entity<SunriseShockWaveComponent> ent, ref ComponentStartup args)
    {
        if (!_timing.ApplyingState || ent.Comp.Duration <= 0f || ent.Comp.Radius <= 0f || ent.Comp.Strength <= 0f ||
            !_xformQuery.TryComp(ent, out var xform) || xform.MapID == MapId.Nullspace)
            return;

        // Во время применения состояния CurTime соответствует серверному снимку, до предсказания.
        var age = _timing.CurTime - _metaData.GetPauseTime(ent) - ent.Comp.StartTime;
        if (age < TimeSpan.Zero || age > FreshSnapshotAge || age.TotalSeconds >= ent.Comp.Duration)
            return;

        _localWaves.Add(ent, new LocalWave(xform.Coordinates, ent.Comp));
    }

    private void OnWaveShutdown(Entity<SunriseShockWaveComponent> ent, ref ComponentShutdown args)
    {
        if (!_localWaves.TryGetValue(ent, out var wave))
            return;

        // Сервер удаляет сущность по своему таймеру. Свежий локальный фронт может ещё расширяться.
        if (wave.Started && _timing.ApplyingState &&
            _timing.CurTime - _metaData.GetPauseTime(ent) + _timing.TickPeriod >=
            ent.Comp.StartTime + TimeSpan.FromSeconds(ent.Comp.Duration))
        {
            wave.SourceExpired = true;
            return;
        }

        _localWaves.Remove(ent);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        foreach (var (uid, wave) in _localWaves)
        {
            if (!wave.SourceExpired)
            {
                if (!_metaQuery.TryComp(uid, out var meta) || (meta.Flags & MetaDataFlags.Detached) != 0 ||
                    !_xformQuery.TryComp(uid, out var xform))
                {
                    _localWaves.Remove(uid);
                    continue;
                }

                wave.Coordinates = xform.Coordinates;
            }

            var pauseSource = wave.SourceExpired ? wave.Coordinates.EntityId : uid;
            if (!_metaQuery.TryComp(pauseSource, out var pauseMeta) || (pauseMeta.Flags & MetaDataFlags.Detached) != 0 ||
                !wave.Coordinates.IsValid(EntityManager))
            {
                _localWaves.Remove(uid);
                continue;
            }

            if (!wave.Started)
            {
                var age = _timing.CurTime - _metaData.GetPauseTime(pauseSource, pauseMeta) - wave.ServerStart;
                if (age > MaxStartShift)
                    _localWaves.Remove(uid);
                else
                    wave.Started = true;
                continue;
            }

            if (!pauseMeta.EntityPaused)
                wave.Elapsed += frameTime;

            if (wave.Elapsed >= wave.Duration)
                _localWaves.Remove(uid);
        }
    }

    internal bool HasLocalWave(EntityUid uid) => _localWaves.ContainsKey(uid);

    internal float ServerAge(EntityUid uid, SunriseShockWaveComponent wave, MetaDataComponent meta)
    {
        var now = _timing.CurTime;
        var ticksAhead = IsClientSide(uid) ? 0 : Math.Max(0L, (long) _timing.CurTick.Value - _timing.LastRealTick.Value);
        var snapshotTime = now - TimeSpan.FromTicks(_timing.TickPeriod.Ticks * ticksAhead);
        var pausedAt = now - _metaData.GetPauseTime(uid, meta);
        var effectiveTime = pausedAt < snapshotTime ? pausedAt : snapshotTime;
        return (float) (effectiveTime - wave.StartTime).TotalSeconds;
    }
}
