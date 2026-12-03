using Content.Client._Sunrise.BloodCult;
using Content.Client.Body;
using Content.Shared._Sunrise.Abilities.Milira;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.Mood;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Mood;

public sealed partial class ClientMoodVisualizerSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SunriseHumanoidBodySystem _body = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<MoodVisualsComponent> ent, ref ComponentStartup args)
    {
        QueueUpdate(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnAfterAutoHandleState(Entity<MoodVisualsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        QueueUpdate(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnLayerVisibilityChanged(Entity<MoodVisualsComponent> ent, ref HumanoidLayerVisibilityChangedEvent args)
    {
        QueueUpdate(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnMarkingsUpdated(Entity<MoodVisualsComponent> ent, ref MarkingsUpdatedEvent args)
    {
        QueueUpdate(ent.Owner);
    }

    private void QueueUpdate(EntityUid uid)
    {
        if (!TryComp<AppearanceComponent>(uid, out var appearance))
            return;

        _appearance.QueueUpdate(uid, appearance);
    }

    [SubscribeLocalEvent]
    private void OnAppearanceChange(Entity<MoodVisualsComponent> ent, ref AppearanceChangeEvent args)
    {
        var sprite = args.Sprite;
        if (sprite is null)
            return;

        if (!_proto.TryIndex(ent.Comp.Marking, out var prototype))
            return;

        var spriteEnt = (ent.Owner, sprite);
        var hiddenByPentagram = HasComp<PentagramComponent>(ent) && HasComp<WingToggleComponent>(ent);

        foreach (var markingSprite in prototype.Sprites)
        {
            if (markingSprite is not SpriteSpecifier.Rsi rsi)
                continue;

            var layerKey = $"{prototype.ID}-{rsi.RsiState}";
            if (!_sprite.LayerMapTryGet(spriteEnt, layerKey, out var layer, false))
                continue;

            sprite.LayerSetShader(layer, "unshaded");
            var visible = TryGetMoodState(ent, args.Component, prototype.BodyPart, rsi.RsiState, out var state);
            _sprite.LayerSetVisible(spriteEnt, layer, visible && !hiddenByPentagram);
            _sprite.LayerSetRsiState(spriteEnt, layer, state ?? rsi.RsiState);
        }
    }

    private bool TryGetMoodState(
        Entity<MoodVisualsComponent> ent,
        AppearanceComponent appearance,
        HumanoidVisualLayers layer,
        string defaultState,
        out string? state)
    {
        state = null;
        if (!_body.IsLayerVisible(ent, layer))
            return false;

        state = defaultState;
        return _appearance.TryGetData<MoodThreshold>(ent, MoodVisuals.CurrentMoodThreshold, out var threshold, appearance)
            ? ent.Comp.MoodStates.TryGetValue(threshold, out state)
            : ent.Comp.VisibleWithoutMood;
    }
}
