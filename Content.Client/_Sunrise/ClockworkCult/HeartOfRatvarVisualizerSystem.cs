using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Manages celestial seal layers on the Heart of Ratvar and activation stages of the Ark of the Clockwork Justicar.
/// </summary>
public sealed partial class HeartOfRatvarVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string BaseLayer = "base";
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

    private void UpdateHeartVisuals(Entity<HeartOfRatvarComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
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
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var stage = Math.Clamp(ent.Comp.ActivationStage, 1, 3);
        var stateName = $"summoning_stage_{stage}";

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), BaseLayer, out var baseIdx, false))
            _sprite.LayerSetRsiState((ent.Owner, sprite), baseIdx, stateName);
        else
            _sprite.LayerSetRsiState((ent.Owner, sprite), 0, stateName);
    }
}
