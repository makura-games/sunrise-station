using System.Numerics;
using Content.Client.Body.Systems;
using Content.Shared._Sunrise.SpaceEffects;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Client.Audio;
using Robust.Client.Graphics; 
using Robust.Client.Player;
using Robust.Shared;
using Robust.Shared.Audio.Components; 
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;

namespace Content.Client._Sunrise.SpaceEffects;

/// <summary>
/// Клиентская система управления визуальным оверлеем вакуума, глухим звучанием, звуком выхода в космос и дыханием в шлеме.
/// </summary>
public sealed partial class SpaceVacuumClientSystem : EntitySystem
{
    /// Клиентская часть системы эффектов вакуума: оверлей, окклюзия звука, предикт интерналов и аудио-события.
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private float _maxRayLength = 15f;
    private bool _wasInVacuum;
    private float _breathingAccumulator;
    private EntityUid? _breathingStream;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        UpdatesOutsidePrediction = true;
        Subs.CVar(_cfg, CVars.AudioRaycastLength, OnRaycastLengthChanged, true);

        _overlayManager.AddOverlay(new SpaceVacuumOverlay());
        _audio.GetOcclusionOverride += CalculateVacuumOcclusion;

        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnLocalPlayerAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnLocalPlayerDetached);
        SubscribeLocalEvent<SpaceVacuumEffectComponent, AfterAutoHandleStateEvent>(OnVacuumStateChanged);
        SubscribeLocalEvent<SpaceVacuumEffectComponent, DidUnequipEvent>(OnClientDidUnequip);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();

        _overlayManager.RemoveOverlay<SpaceVacuumOverlay>();
        _audio.GetOcclusionOverride -= CalculateVacuumOcclusion;
        StopBreathingSound();
    }

    private void OnLocalPlayerAttached(LocalPlayerAttachedEvent args)
    {
        _wasInVacuum = TryComp<SpaceVacuumEffectComponent>(args.Entity, out var vacuum) && vacuum.InVacuum;
        _breathingAccumulator = 0f;
        StopBreathingSound();
    }

    private void OnLocalPlayerDetached(LocalPlayerDetachedEvent args)
    {
        _wasInVacuum = false;
        _breathingAccumulator = 0f;
        StopBreathingSound();
    }

    private void OnRaycastLengthChanged(float value)
    {
        _maxRayLength = value;
    }

    private void OnClientDidUnequip(Entity<SpaceVacuumEffectComponent> ent, ref DidUnequipEvent args)
    {
        if (ent.Owner != _playerManager.LocalEntity)
            return;

        if (args.Slot is not ("outerClothing" or "head"))
            return;

        _breathingAccumulator = 0f;
        StopBreathingSound();
    }

    private void OnVacuumStateChanged(Entity<SpaceVacuumEffectComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Owner != _playerManager.LocalEntity)
            return;

        if (!_wasInVacuum && ent.Comp.InVacuum)
        {
            _audio.PlayGlobal(ent.Comp.VacuumEnterSound, ent.Owner);
        }

        if (!ent.Comp.IsBreathingInSuit)
        {
            _breathingAccumulator = 0f;
            StopBreathingSound();
        }

        _wasInVacuum = ent.Comp.InVacuum;
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var localEntity = _playerManager.LocalEntity;
        if (localEntity == null ||
            !TryComp<SpaceVacuumEffectComponent>(localEntity, out var vacuum) ||
            !vacuum.IsBreathingInSuit ||
            !HasPredictedSuitAndHelmet(localEntity.Value) ||
            !_internals.AreInternalsWorking(localEntity.Value))
        {
            _breathingAccumulator = 0f;
            StopBreathingSound();
            return;
        }

        _breathingAccumulator += frameTime;
        if (_breathingAccumulator >= vacuum.SuitBreathingInterval)
        {
            _breathingAccumulator = 0f;
            StopBreathingSound();
            _breathingStream = _audio.PlayGlobal(vacuum.SuitBreathingSound, Filter.Local(), false)?.Entity;
        }
    }

    private bool HasPredictedSuitAndHelmet(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "outerClothing", out _) &&
               _inventory.TryGetSlotEntity(uid, "head", out _);
    }

    private void StopBreathingSound()
    {
        if (_breathingStream == null)
            return;

        var stream = _breathingStream.Value;
        _breathingStream = null;

        if (!Exists(stream))
            return;

        if (TryComp<AudioComponent>(stream, out var audioComp))
        {
            _audio.SetGain(stream, 0f, audioComp);
            _audio.Stop(stream, audioComp);
        }
        else
        {
            _audio.Stop(stream);
        }
    }

    private float CalculateVacuumOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEnt)
    {
        var baseOcclusion = 0f;
        if (distance > 0.1f)
        {
            var rayLength = MathF.Min(distance, _maxRayLength);
            var ray = new CollisionRay(listener.Position, delta / distance, _audio.OcclusionCollisionMask);
            baseOcclusion = _physics.IntersectRayPenetration(listener.MapId, ray, rayLength, ignoredEnt);
        }

        if (!TryComp<SpaceVacuumEffectComponent>(_playerManager.LocalEntity, out var vacuum) || !vacuum.InVacuum)
            return baseOcclusion;

        return baseOcclusion + vacuum.VacuumOcclusion * vacuum.AudioEffectMultiplier;
    }
}
