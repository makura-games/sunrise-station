using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Temperature.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Показывает частицы огня на горящих сущностях и на всегда горячих объектах
/// с <see cref="FireParticleVisualsComponent"/>, подгоняя область эмиссии под спрайт.
/// </summary>
public sealed partial class FlammableParticleSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private ParticleVisualAnchorSystem _anchors = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private EntityQuery<AlwaysHotComponent> _alwaysHotQuery = default!;
    [Dependency] private EntityQuery<FireParticleVisualsComponent> _visualsQuery = default!;

    private static readonly ProtoId<ParticleOrchestraPrototype> DefaultOrchestra = "FireAmbient";

    private const float MaxStacks = 10f;
    private const float MinFireIntensity = 1f;
    private const float MaxFireIntensity = 2f;
    private const float AlwaysHotIntensity = 1.25f;

    /// <summary>Доля спрайта, которую занимает область эмиссии огня.</summary>
    private const float FireSourceCoverage = 0.85f;

    private readonly Dictionary<EntityUid, FireState> _active = [];
    private readonly List<EntityUid> _stale = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FlammableComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<FlammableComponent, ComponentShutdown>(OnFlammableShutdown);
        SubscribeLocalEvent<FireParticleVisualsComponent, ComponentStartup>(OnVisualsStartup);
        SubscribeLocalEvent<FireParticleVisualsComponent, ComponentShutdown>(OnVisualsShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var state in _active.Values)
            _orchestra.Stop(state.Orchestra);

        _active.Clear();
        _stale.Clear();
    }

    private void OnAppearanceChange(Entity<FlammableComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!_appearance.TryGetData(ent, FireVisuals.OnFire, out bool onFire, args.Component) || !onFire)
        {
            if (!IsAlwaysBurning(ent))
                StopState(ent);

            return;
        }

        if (!_appearance.TryGetData(ent, FireVisuals.FireStacks, out float stacks, args.Component))
            stacks = 0f;

        var intensity = Math.Clamp(stacks / MaxStacks * MaxFireIntensity, MinFireIntensity, MaxFireIntensity);
        _orchestra.UpdateIntensity(EnsureState(ent).Orchestra, intensity);
    }

    private void OnFlammableShutdown(Entity<FlammableComponent> ent, ref ComponentShutdown args)
    {
        if (!IsAlwaysBurning(ent))
            StopState(ent);
    }

    private void OnVisualsStartup(Entity<FireParticleVisualsComponent> ent, ref ComponentStartup args)
    {
        if (_alwaysHotQuery.HasComp(ent))
            _orchestra.UpdateIntensity(EnsureState(ent).Orchestra, AlwaysHotIntensity);
    }

    private void OnVisualsShutdown(Entity<FireParticleVisualsComponent> ent, ref ComponentShutdown args)
    {
        StopState(ent);
    }

    // Всегда горячий объект горит без состояния OnFire, но только если ему явно заданы частицы огня.
    private bool IsAlwaysBurning(EntityUid uid)
        => _alwaysHotQuery.HasComp(uid) && _visualsQuery.HasComp(uid);

    // Спрайт горящей сущности может менять размер и поворот, поэтому область эмиссии подгоняется каждый кадр.
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _stale.Clear();
        foreach (var (uid, state) in _active)
        {
            if (TerminatingOrDeleted(uid))
                _stale.Add(uid);
            else
                UpdateGeometry(uid, state);
        }

        foreach (var uid in _stale)
            StopState(uid);
    }

    private FireState EnsureState(EntityUid uid)
    {
        if (_active.TryGetValue(uid, out var state))
            return state;

        _visualsQuery.TryComp(uid, out var visuals);
        state = new FireState(
            _orchestra.Start(new ParticleOrchestraSpecifier(visuals?.Orchestra ?? DefaultOrchestra), uid),
            visuals?.Offset ?? Vector2.Zero,
            visuals?.FillSprite ?? true);
        _active[uid] = state;
        UpdateGeometry(uid, state);
        return state;
    }

    private void UpdateGeometry(EntityUid uid, FireState state)
    {
        if (state.FillSprite &&
            _anchors.TryGetEmissionBox(
                uid,
                state.LocalOffset,
                FireSourceCoverage,
                out var spriteOffset,
                out var halfExtents))
        {
            _orchestra.UpdateSpawnOffset(state.Orchestra, spriteOffset);
            state.GeometryOverrides ??= new ParticleRuntimeOverrides { EmissionShape = ParticleEmissionShapeType.Box };
            state.GeometryOverrides.EmissionBoxExtents = halfExtents;
            _orchestra.UpdateRuntime(state.Orchestra, state.GeometryOverrides);
            return;
        }

        _orchestra.UpdateSpawnOffset(state.Orchestra, _anchors.TransformLocalOffset(uid, state.LocalOffset));
    }

    private void StopState(EntityUid uid)
    {
        if (_active.Remove(uid, out var state))
            _orchestra.Stop(state.Orchestra);
    }

    private sealed class FireState(ActiveParticleOrchestra? orchestra, Vector2 localOffset, bool fillSprite)
    {
        public readonly ActiveParticleOrchestra? Orchestra = orchestra;
        public readonly Vector2 LocalOffset = localOffset;
        public readonly bool FillSprite = fillSprite;
        public ParticleRuntimeOverrides? GeometryOverrides;
    }
}
