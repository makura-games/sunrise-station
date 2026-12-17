using System.Linq;
using Content.Client.Mech;
using Content.Shared._Sunrise.Mech;
using Content.Shared.Mech;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.Client._Sunrise.Mech;

/// <summary>
/// Управляет проигрыванием анимации гусениц меха в зависимости от его движения.
/// </summary>
public sealed partial class MechTrackAnimationSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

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
        if (!IsAboveMinSpeed(ent))
            return;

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
            if (!TryComp<MechTrackAnimationComponent>(uid, out var comp))
            {
                _movingMechs.Remove(uid);
                continue;
            }

            if (!IsAboveMinSpeed((uid, comp)))
            {
                _movingMechs.Remove(uid);
                UpdateTrackAnimation((uid, comp), false);
            }
        }
    }

    private bool IsAboveMinSpeed(Entity<MechTrackAnimationComponent> ent, PhysicsComponent? physics = null)
    {
        // Проверяем, нажата ли хоть одна клавиша направления движения на мехе
        if (!TryComp<InputMoverComponent>(ent.Owner, out var mover)
            || (mover.HeldMoveButtons & MoveButtons.AnyDirection) == MoveButtons.None)
        {
            return false;
        }

        if (!Resolve(ent, ref physics, false))
            return false;

        return physics.LinearVelocity.LengthSquared() > ent.Comp.MinSpeed * ent.Comp.MinSpeed;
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
