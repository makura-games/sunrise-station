using System.Numerics;
using Content.Shared._Sunrise.SpaceEffects;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.Client._Sunrise.SpaceEffects;

/// <summary>
/// Клиентская система управления визуальным оверлеем вакуума, глухим звучанием и звуком выхода в космос.
/// </summary>
public sealed partial class SpaceVacuumClientSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private const float MaxRayLength = 15f;
    private bool _wasInVacuum;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        _overlayManager.AddOverlay(new SpaceVacuumOverlay());
        _audio.GetOcclusionOverride += CalculateVacuumOcclusion;

        SubscribeLocalEvent<SpaceVacuumEffectComponent, AfterAutoHandleStateEvent>(OnVacuumStateChanged);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();

        _overlayManager.RemoveOverlay<SpaceVacuumOverlay>();
        _audio.GetOcclusionOverride -= CalculateVacuumOcclusion;
    }

    private void OnVacuumStateChanged(EntityUid uid, SpaceVacuumEffectComponent component, ref AfterAutoHandleStateEvent args)
    {
        if (uid != _playerManager.LocalEntity)
            return;

        // Проигрываем низкий глухой гул только в момент резкого перехода из атмосферы в вакуум
        if (!_wasInVacuum && component.InVacuum)
        {
            _audio.PlayGlobal(component.VacuumEnterSound, uid);
        }

        _wasInVacuum = component.InVacuum;
    }

    private float CalculateVacuumOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEnt)
    {
        var baseOcclusion = 0f;
        if (distance > 0.1f)
        {
            var rayLength = MathF.Min(distance, MaxRayLength);
            var ray = new CollisionRay(listener.Position, delta / distance, _audio.OcclusionCollisionMask);
            baseOcclusion = _physics.IntersectRayPenetration(listener.MapId, ray, rayLength, ignoredEnt);
        }

        if (!TryComp<SpaceVacuumEffectComponent>(_playerManager.LocalEntity, out var vacuum) || !vacuum.InVacuum)
            return baseOcclusion;

        return baseOcclusion + vacuum.VacuumOcclusion * vacuum.AudioEffectMultiplier;
    }
}
