using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Управляет слоями небесных печатей на Сердце Ратвара, стадиями/срывом/прорывом Ковчега Правосудия.
/// </summary>
public sealed partial class HeartOfRatvarVisualizerSystem : EntitySystem
{
    private const float GatewayGrowthFraction = 0.96f;
    private const float GatewayGrowthScale = 4.2f;
    private const float GatewayFinalScale = 4.6f;
    private const float GatewayFinalAlpha = 0.15f;
    private const float DisruptedGatewayScale = 1.35f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private const string BaseLayer = "base";
    private const string GatewayLayer = "gateway";
    private const string DialCurseLayer = "curse_dial";
    private const string UpperCurseLayer = "curse_upper";
    private const string LowerCurseLayer = "curse_lower";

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

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<ArkOfClockworkJusticarComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var ark, out var sprite))
        {
            if (!ark.Breaching || ark.BreachStartTime == TimeSpan.Zero)
                continue;

            if (!_sprite.LayerMapTryGet((uid, sprite), GatewayLayer, out var gatewayIdx, false))
                continue;

            var duration = Math.Max(0.01, ark.BreachDuration.TotalSeconds);
            var progress = (float)Math.Clamp((curTime - ark.BreachStartTime).TotalSeconds / duration, 0.0, 1.0);

            if (progress < GatewayGrowthFraction)
            {
                var t = progress / GatewayGrowthFraction;
                var scale = MathHelper.Lerp(1.0f, GatewayGrowthScale, t);
                _sprite.LayerSetScale((uid, sprite), gatewayIdx, new Vector2(scale, scale));
                _sprite.LayerSetColor((uid, sprite), gatewayIdx, Color.White);
            }
            else
            {
                var t = (progress - GatewayGrowthFraction) / (1f - GatewayGrowthFraction);
                var scale = MathHelper.Lerp(GatewayGrowthScale, GatewayFinalScale, t);
                var alpha = MathHelper.Lerp(1.0f, GatewayFinalAlpha, t);
                _sprite.LayerSetScale((uid, sprite), gatewayIdx, new Vector2(scale, scale));
                _sprite.LayerSetColor((uid, sprite), gatewayIdx, Color.White.WithAlpha(alpha));
            }
        }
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

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), BaseLayer, out var baseIdx, false))
        {
            _sprite.LayerSetRsiState((ent.Owner, sprite), baseIdx, stateName);
            _sprite.LayerSetColor((ent.Owner, sprite), baseIdx, Color.White);
            _sprite.LayerSetScale((ent.Owner, sprite), baseIdx, Vector2.One);
        }
        else
        {
            _sprite.LayerSetRsiState((ent.Owner, sprite), 0, stateName);
            _sprite.LayerSetColor((ent.Owner, sprite), 0, Color.White);
            _sprite.LayerSetScale((ent.Owner, sprite), 0, Vector2.One);
        }

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), GatewayLayer, out var gatewayIdx, false))
        {
            if (ent.Comp.Disrupting)
            {
                _sprite.LayerSetVisible((ent.Owner, sprite), gatewayIdx, true);
                _sprite.LayerSetRsiState((ent.Owner, sprite), gatewayIdx, ent.Comp.DisruptedGatewayState);
                _sprite.LayerSetScale((ent.Owner, sprite), gatewayIdx, new Vector2(DisruptedGatewayScale));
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
