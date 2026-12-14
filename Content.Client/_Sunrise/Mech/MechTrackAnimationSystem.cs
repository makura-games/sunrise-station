using System.Linq;
using Content.Client.Mech;
using Content.Shared._Sunrise.Mech;
using Content.Shared.Mech;
using Robust.Client.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.Client._Sunrise.Mech;

/// <summary>
/// Управляет проигрыванием анимации гусениц меха в зависимости от его движения.
/// </summary>
public sealed partial class MechTrackAnimationSystem : EntitySystem
{
    /// <summary>
    /// Отвечает за включение и остановку анимации слоя гусениц на клиенте при изменении скорости и внешнего вида меха.
    /// </summary>
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    private readonly HashSet<EntityUid> _movingMechs = new();
    private float _checkTimer;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MechTrackAnimationComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MechTrackAnimationComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<MechTrackAnimationComponent, AppearanceChangeEvent>(OnAppearanceChange, after: [typeof(MechSystem)]);
    }

    private void OnStartup(Entity<MechTrackAnimationComponent> ent, ref ComponentStartup args)
    {
        UpdateTrackAnimation(ent, false);
    }

    private void OnMove(Entity<MechTrackAnimationComponent> ent, ref MoveEvent args)
    {
        if (_movingMechs.Add(ent))
            UpdateTrackAnimation(ent, true);
    }

    private void OnAppearanceChange(Entity<MechTrackAnimationComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        UpdateTrackAnimation(ent, _movingMechs.Contains(ent), args.Sprite);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_movingMechs.Count == 0)
            return;

        _checkTimer += frameTime;
        if (_checkTimer < 0.1f)
            return;

        _checkTimer = 0f;

        foreach (var uid in _movingMechs.ToArray())
        {
            if (!TryComp<MechTrackAnimationComponent>(uid, out var comp) || !TryComp<PhysicsComponent>(uid, out var physics))
            {
                _movingMechs.Remove(uid);
                continue;
            }

            if (physics.LinearVelocity.LengthSquared() <= comp.MinSpeed * comp.MinSpeed)
            {
                _movingMechs.Remove(uid);
                UpdateTrackAnimation((uid, comp), false);
            }
        }
    }

    private void UpdateTrackAnimation(Entity<MechTrackAnimationComponent> ent, bool isMoving, SpriteComponent? sprite = null)
    {
        if (!Resolve(ent, ref sprite, false))
            return;

        if (!_sprite.LayerMapTryGet((ent, sprite), ent.Comp.Layer, out var layerIndex, false))
            return;

        var isOpenOrBroken = (_appearance.TryGetData<bool>(ent, MechVisuals.Open, out var open) && open)
            || (_appearance.TryGetData<bool>(ent, MechVisuals.Broken, out var broken) && broken);

        var shouldAnimate = isMoving && !isOpenOrBroken;
        _sprite.LayerSetAutoAnimated((ent, sprite), layerIndex, shouldAnimate);
    }
}
