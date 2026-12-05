using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Client.GameObjects;
using Robust.Client.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Управляет слоями небесных печатей на Сердце Ратвара, стадиями/срывом/прорывом Ковчега Правосудия.
/// </summary>
public sealed partial class HeartOfRatvarVisualizerSystem : EntitySystem
{
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private const string BaseLayer = "base";
    private const string GatewayLayer = "gateway";
    private const string DialCurseLayer = "curse_dial";
    private const string UpperCurseLayer = "curse_upper";
    private const string LowerCurseLayer = "curse_lower";
    private const string PulseLayer = "pulse";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeartOfRatvarComponent, ComponentStartup>(OnHeartStartup);
        SubscribeLocalEvent<HeartOfRatvarComponent, AfterAutoHandleStateEvent>(OnHeartState);

        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, ComponentStartup>(OnArkStartup);
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, AfterAutoHandleStateEvent>(OnArkState);
    }

    private void OnHeartStartup(Entity<HeartOfRatvarComponent> ent, ref ComponentStartup args)
    {
        UpdateHeartVisuals(ent);
    }

    private void OnHeartState(Entity<HeartOfRatvarComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateHeartVisuals(ent);
    }

    private void OnArkStartup(Entity<ArkOfClockworkJusticarComponent> ent, ref ComponentStartup args)
    {
        UpdateArkVisuals(ent);
    }

    private void OnArkState(Entity<ArkOfClockworkJusticarComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateArkVisuals(ent);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var ticksAhead = _timing.LastRealTick.Value == 0 ? 0 : Math.Max(0L, (long) _timing.CurTick.Value - _timing.LastRealTick.Value);
        var snapshotTime = now - TimeSpan.FromTicks(_timing.TickPeriod.Ticks * ticksAhead);
        UpdateGateways(now, snapshotTime);
        UpdatePulses(now, snapshotTime);
    }

    private void UpdateGateways(TimeSpan now, TimeSpan snapshotTime)
    {
        var query = AllEntityQuery<ArkOfClockworkJusticarComponent, SpriteComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var ark, out var sprite, out var meta))
        {
            if (!ark.Breaching || ark.BreachStartTime == TimeSpan.Zero || (meta.Flags & MetaDataFlags.Detached) != 0)
                continue;

            if (!_sprite.LayerMapTryGet((uid, sprite), GatewayLayer, out var gatewayIdx, false))
                continue;

            var duration = Math.Max(0.01, ark.BreachDuration.TotalSeconds);
            var visualTime = GetVisualTime(uid, meta, now, snapshotTime);
            var progress = (float)Math.Clamp((visualTime - ark.BreachStartTime).TotalSeconds / duration, 0.0, 1.0);
            var growthFraction = Math.Clamp(ark.GatewayGrowthFraction, 0.001f, 0.999f);

            if (progress < growthFraction)
            {
                var t = progress / growthFraction;
                var scale = MathHelper.Lerp(1.0f, ark.GatewayGrowthScale, t);
                _sprite.LayerSetScale((uid, sprite), gatewayIdx, new Vector2(scale, scale));
                _sprite.LayerSetColor((uid, sprite), gatewayIdx, Color.White);
            }
            else
            {
                var t = (progress - growthFraction) / (1f - growthFraction);
                var scale = MathHelper.Lerp(ark.GatewayGrowthScale, ark.GatewayFinalScale, t);
                var alpha = MathHelper.Lerp(1.0f, ark.GatewayFinalAlpha, t);
                _sprite.LayerSetScale((uid, sprite), gatewayIdx, new Vector2(scale, scale));
                _sprite.LayerSetColor((uid, sprite), gatewayIdx, Color.White.WithAlpha(alpha));
            }
        }
    }

    private void UpdatePulses(TimeSpan now, TimeSpan snapshotTime)
    {
        var query = AllEntityQuery<ClockworkHeartPulseComponent, SpriteComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var pulse, out var sprite, out var meta))
        {
            if (pulse.StartTime is not { } start || (meta.Flags & MetaDataFlags.Detached) != 0 ||
                !_sprite.LayerMapTryGet((uid, sprite), PulseLayer, out var layer, false))
                continue;

            var pulseTime = GetVisualTime(uid, meta, now, snapshotTime);
            var age = MathF.Max(0f, (float) (pulseTime - start).TotalSeconds);
            _sprite.LayerSetAutoAnimated((uid, sprite), layer, false);
            _sprite.LayerSetAnimationTime((uid, sprite), layer, age);
        }
    }

    private TimeSpan GetVisualTime(EntityUid uid, MetaDataComponent meta, TimeSpan now, TimeSpan snapshotTime)
    {
        var unpausedTime = now - _metaData.GetPauseTime(uid, meta);
        return unpausedTime < snapshotTime ? unpausedTime : snapshotTime;
    }

    private void UpdateHeartVisuals(Entity<HeartOfRatvarComponent> ent)
    {
        if (!_spriteQuery.TryGetComponent(ent.Owner, out var sprite))
            return;

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), DialCurseLayer, out var dialIdx, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), dialIdx, ent.Comp.CurseDial);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), UpperCurseLayer, out var upperIdx, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), upperIdx, ent.Comp.CurseUpper);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), LowerCurseLayer, out var lowerIdx, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), lowerIdx, ent.Comp.CurseLower);
    }

    private void UpdateArkVisuals(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        if (!_spriteQuery.TryGetComponent(ent.Owner, out var sprite))
            return;

        var stage = Math.Clamp((int) ent.Comp.ActivationStage, 1, 3);
        var states = ent.Comp.StageSpriteStates;
        if (states.Length == 0)
            return;
        var stateName = states[Math.Clamp(stage - 1, 0, states.Length - 1)];

        // Слой основания обязателен: ошибку прототипа диагностирует SpriteSystem.
        if (!_sprite.LayerMapTryGet((ent.Owner, sprite), BaseLayer, out var baseIdx, true))
            return;

        _sprite.LayerSetRsiState((ent.Owner, sprite), baseIdx, stateName);
        _sprite.LayerSetColor((ent.Owner, sprite), baseIdx, Color.White);
        _sprite.LayerSetScale((ent.Owner, sprite), baseIdx, Vector2.One);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), GatewayLayer, out var gatewayIdx, true))
        {
            if (ent.Comp.Disrupting)
            {
                _sprite.LayerSetVisible((ent.Owner, sprite), gatewayIdx, true);
                _sprite.LayerSetRsiState((ent.Owner, sprite), gatewayIdx, ent.Comp.DisruptedGatewayState);
                _sprite.LayerSetScale((ent.Owner, sprite), gatewayIdx, new Vector2(ent.Comp.DisruptedGatewayScale));
                _sprite.LayerSetColor((ent.Owner, sprite), gatewayIdx, Color.White);
            }
            else if (ent.Comp.Breaching)
            {
                _sprite.LayerSetVisible((ent.Owner, sprite), gatewayIdx, true);
                _sprite.LayerSetRsiState((ent.Owner, sprite), gatewayIdx, ent.Comp.ActiveGatewayState);
                _sprite.LayerSetColor((ent.Owner, sprite), gatewayIdx, Color.White);
            }
            else
            {
                _sprite.LayerSetVisible((ent.Owner, sprite), gatewayIdx, false);
                _sprite.LayerSetScale((ent.Owner, sprite), gatewayIdx, Vector2.One);
                _sprite.LayerSetColor((ent.Owner, sprite), gatewayIdx, Color.White);
            }
        }

        _sprite.SetScale((ent.Owner, sprite), Vector2.One);
        _sprite.SetColor((ent.Owner, sprite), Color.White);
    }
}
