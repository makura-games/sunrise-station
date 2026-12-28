using System.Numerics;
using Content.Client.Toggleable;
using Content.Shared._Sunrise.Particles;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
using Robust.Shared.Maths;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Держит оркестр из <see cref="ToggleParticleVisualsComponent"/> включённым, пока предмет активирован,
/// и ведёт точку эмиссии за слоем предмета на земле или в руке.
/// </summary>
public sealed partial class ToggleParticleVisualsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private ParticleVisualAnchorSystem _anchors = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<ItemToggleComponent> _toggleQuery = default!;
    [Dependency] private EntityQuery<ToggleParticleVisualsComponent> _visualsQuery = default!;
    [Dependency] private EntityQuery<ToggleableVisualsComponent> _toggleVisualsQuery = default!;

    /// <summary>По скольким непрозрачным пикселям слоя усредняется точка эмиссии.</summary>
    private const int MaxLayerSamples = 8;

    private readonly Dictionary<EntityUid, ActiveParticleOrchestra> _active = [];
    private readonly Dictionary<EntityUid, HeldParticleVisual> _heldVisuals = [];
    private readonly List<EntityUid> _heldVisualsToRefresh = [];
    private readonly List<string> _heldLayerKeys = [];
    private readonly List<Vector2> _layerSamples = new(MaxLayerSamples);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ToggleParticleVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ToggleParticleVisualsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ToggleParticleVisualsComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<ToggleParticleVisualsComponent, HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
        SubscribeLocalEvent<ToggleParticleVisualsComponent, AppearanceChangeEvent>(OnAppearanceChanged,
            after: [typeof(ToggleableVisualsSystem)]);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var orchestra in _active.Values)
            _orchestra.Stop(orchestra);

        _active.Clear();
        _heldVisuals.Clear();
        _heldVisualsToRefresh.Clear();
        _heldLayerKeys.Clear();
        _layerSamples.Clear();
    }

    // Поворот владельца и вращение лежащего предмета не поднимают событий, поэтому точка эмиссии сверяется каждый кадр.
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _heldVisualsToRefresh.Clear();
        foreach (var (item, heldVisual) in _heldVisuals)
        {
            if (TerminatingOrDeleted(item) ||
                TerminatingOrDeleted(heldVisual.Holder) ||
                !_hands.IsHolding(heldVisual.Holder, item))
            {
                _heldVisualsToRefresh.Add(item);
                continue;
            }

            if (!_spriteQuery.TryComp(heldVisual.Holder, out var sprite) ||
                _anchors.GetFacingDirection(heldVisual.Holder) != heldVisual.Facing ||
                sprite.Rotation != heldVisual.SpriteRotation ||
                sprite.Offset != heldVisual.SpriteOffset)
            {
                _heldVisualsToRefresh.Add(item);
            }
        }

        foreach (var item in _heldVisualsToRefresh)
        {
            if (!_heldVisuals.TryGetValue(item, out var heldVisual))
                continue;

            if (!TryRefreshHeldVisual(item, heldVisual, out var refreshed))
            {
                _heldVisuals.Remove(item);
                Stop(item);

                if (_visualsQuery.TryComp(item, out var visuals) &&
                    _toggleQuery.TryComp(item, out var toggle) &&
                    toggle.Activated)
                {
                    SetActive(item, visuals, true);
                }

                continue;
            }

            _heldVisuals[item] = refreshed;
            if (_active.TryGetValue(item, out var orchestra) &&
                orchestra.Context.Source == refreshed.Holder)
            {
                _orchestra.UpdateSpawnOffset(orchestra, refreshed.SpawnOffset);
            }
        }

        foreach (var (item, orchestra) in _active)
        {
            if (_heldVisuals.ContainsKey(item) ||
                orchestra.Context.Source != item ||
                !_visualsQuery.TryComp(item, out var visuals))
            {
                continue;
            }

            _orchestra.UpdateSpawnOffset(orchestra, GetGroundOffset(item, visuals));
        }
    }

    private void OnStartup(Entity<ToggleParticleVisualsComponent> ent, ref ComponentStartup args)
    {
        if (_toggleQuery.TryComp(ent, out var toggle))
            SetActive(ent, ent.Comp, toggle.Activated);
    }

    private void OnShutdown(Entity<ToggleParticleVisualsComponent> ent, ref ComponentShutdown args)
    {
        Stop(ent);
        _heldVisuals.Remove(ent);
    }

    private void OnToggled(Entity<ToggleParticleVisualsComponent> ent, ref ItemToggledEvent args)
    {
        SetActive(ent, ent.Comp, args.Activated);
    }

    private void OnHeldVisualsUpdated(Entity<ToggleParticleVisualsComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        if (TryGetHeldVisual(args.User, ent, args.RevealedLayers, out var heldVisual))
            _heldVisuals[ent] = heldVisual;
        else
            _heldVisuals.Remove(ent);

        if (_toggleQuery.TryComp(ent, out var toggle) && toggle.Activated)
            SetActive(ent, ent.Comp, true);
    }

    private void OnAppearanceChanged(Entity<ToggleParticleVisualsComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!_appearance.TryGetData<bool>(ent, ToggleableVisuals.Enabled, out var enabled, args.Component))
            return;

        SetActive(ent, ent.Comp, enabled);
    }

    private void SetActive(EntityUid uid, ToggleParticleVisualsComponent component, bool active)
    {
        if (!active)
        {
            Stop(uid);
            return;
        }

        // Предмет в руке не рисуется сам, поэтому оркестр привязывается к спрайту владельца.
        var source = uid;
        var spawnOffset = GetGroundOffset(uid, component);
        if (_heldVisuals.TryGetValue(uid, out var heldVisual))
        {
            source = heldVisual.Holder;
            spawnOffset = heldVisual.SpawnOffset;
        }

        if (_active.TryGetValue(uid, out var activeOrchestra))
        {
            if (activeOrchestra.Context.Source == source)
            {
                _orchestra.UpdateSpawnOffset(activeOrchestra, spawnOffset);
                return;
            }

            Stop(uid);
        }

        if (_orchestra.Start(
                new ParticleOrchestraSpecifier(component.Orchestra)
                {
                    SpawnOffset = spawnOffset,
                },
                source) is { } orchestra)
            _active.Add(uid, orchestra);
    }

    private void Stop(EntityUid uid)
    {
        if (!_active.Remove(uid, out var orchestra))
            return;

        _orchestra.Stop(orchestra);
    }

    private bool TryGetHeldVisual(
        EntityUid holder,
        EntityUid item,
        HashSet<string> revealedLayers,
        out HeldParticleVisual heldVisual)
    {
        heldVisual = default;
        if (!_spriteQuery.TryComp(holder, out var sprite) ||
            !_visualsQuery.TryComp(item, out var component))
        {
            return false;
        }

        _toggleVisualsQuery.TryComp(item, out var visuals);
        ParticleToggleLayers.CollectToggleLayers(visuals, revealedLayers, _heldLayerKeys);

        // Без слоя включённого состояния точка эмиссии берётся у рук владельца.
        var layerKeys = _heldLayerKeys.ToArray();
        var spawnOffset = GetHeldSpawnOffset(holder, sprite, layerKeys, component.Lift);
        heldVisual = new HeldParticleVisual(
            holder,
            layerKeys,
            _anchors.GetFacingDirection(holder),
            sprite.Rotation,
            sprite.Offset,
            spawnOffset);
        return true;
    }

    private bool TryRefreshHeldVisual(
        EntityUid item,
        HeldParticleVisual heldVisual,
        out HeldParticleVisual refreshed)
    {
        refreshed = default;
        if (TerminatingOrDeleted(heldVisual.Holder) ||
            !_hands.IsHolding(heldVisual.Holder, item) ||
            !_spriteQuery.TryComp(heldVisual.Holder, out var sprite) ||
            !_visualsQuery.TryComp(item, out var component))
        {
            return false;
        }

        refreshed = new HeldParticleVisual(
            heldVisual.Holder,
            heldVisual.LayerKeys,
            _anchors.GetFacingDirection(heldVisual.Holder),
            sprite.Rotation,
            sprite.Offset,
            GetHeldSpawnOffset(heldVisual.Holder, sprite, heldVisual.LayerKeys, component.Lift));
        return true;
    }

    private Vector2 GetHeldSpawnOffset(
        EntityUid holder,
        SpriteComponent sprite,
        IReadOnlyList<string> layerKeys,
        float lift)
    {
        _layerSamples.Clear();
        foreach (var key in layerKeys)
        {
            _anchors.AddOpaqueLayerSampleOffsets(
                (holder, sprite),
                key,
                _layerSamples,
                MaxLayerSamples - _layerSamples.Count);

            if (_layerSamples.Count >= MaxLayerSamples)
                break;
        }

        var spawnOffset = TryGetSampleCenter(out var sampleCenter)
            ? sampleCenter
            : _anchors.GetOffset(holder, ParticleVisualAnchor.Hands);
        return ApplyLift(spawnOffset, lift);
    }

    private Vector2 GetGroundOffset(EntityUid item, ToggleParticleVisualsComponent component)
    {
        if (component.SpriteLayer == null || !_spriteQuery.TryComp(item, out var sprite))
            return ApplyLift(component.FallbackOffset, component.Lift);

        _layerSamples.Clear();
        _anchors.AddOpaqueLayerSampleOffsets(
            (item, sprite),
            component.SpriteLayer,
            _layerSamples,
            MaxLayerSamples);

        var spawnOffset = TryGetSampleCenter(out var sampleCenter)
            ? sampleCenter
            : component.FallbackOffset;
        return ApplyLift(spawnOffset, component.Lift);
    }

    private Vector2 ApplyLift(Vector2 offset, float lift)
        => offset + _anchors.GetScreenUpWorldDirection() * lift;

    private bool TryGetSampleCenter(out Vector2 center)
    {
        center = Vector2.Zero;
        if (_layerSamples.Count == 0)
            return false;

        foreach (var sample in _layerSamples)
            center += sample;

        center /= _layerSamples.Count;
        return true;
    }

    private readonly record struct HeldParticleVisual(
        EntityUid Holder,
        string[] LayerKeys,
        Direction Facing,
        Angle SpriteRotation,
        Vector2 SpriteOffset,
        Vector2 SpawnOffset);
}
