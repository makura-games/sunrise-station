using Content.Client.Mech;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.Client._Sunrise.Mech;

/// <summary>
/// Управляет проигрыванием анимации гусениц меха в зависимости от его скорости движения.
/// </summary>
public sealed partial class MechTrackAnimationSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MechComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MechComponent, AppearanceChangeEvent>(OnAppearanceChange, after: [typeof(MechSystem)]);
    }

    private void OnStartup(Entity<MechComponent> ent, ref ComponentStartup args)
    {
        if (!ent.Comp.AnimateTracksOnMove)
            return;

        UpdateTrackAnimation(ent, false);
    }

    private void OnAppearanceChange(Entity<MechComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!ent.Comp.AnimateTracksOnMove || args.Sprite == null)
            return;

        var isMoving = TryComp<PhysicsComponent>(ent, out var physics)
            && physics.LinearVelocity.LengthSquared() > ent.Comp.TrackAnimationMinSpeed * ent.Comp.TrackAnimationMinSpeed;

        UpdateTrackAnimation(ent, isMoving, args.Sprite);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<MechComponent, SpriteComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var comp, out var sprite, out var physics))
        {
            if (!comp.AnimateTracksOnMove)
                continue;

            var isMoving = physics.LinearVelocity.LengthSquared() > comp.TrackAnimationMinSpeed * comp.TrackAnimationMinSpeed;
            UpdateTrackAnimation((uid, comp), isMoving, sprite);
        }
    }

    private void UpdateTrackAnimation(Entity<MechComponent> ent, bool isMoving, SpriteComponent? sprite = null)
    {
        if (!Resolve(ent, ref sprite, false))
            return;

        if (!_sprite.LayerMapTryGet((ent, sprite), MechVisualLayers.Base, out var layerIndex, false))
            return;

        var isOpenOrBroken = (_appearance.TryGetData<bool>(ent, MechVisuals.Open, out var open) && open)
            || (_appearance.TryGetData<bool>(ent, MechVisuals.Broken, out var broken) && broken);

        var shouldAnimate = isMoving && !isOpenOrBroken;

        if (_sprite.TryGetLayer((ent, sprite), layerIndex, out var layer, false) && layer.AutoAnimated != shouldAnimate)
            _sprite.LayerSetAutoAnimated((ent, sprite), layerIndex, shouldAnimate);
    }
}
