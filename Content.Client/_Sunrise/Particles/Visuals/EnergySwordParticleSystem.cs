using System.Numerics;
using Content.Client.Toggleable;
using Content.Shared._Sunrise.Particles;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Melee.EnergySword;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Проигрывает вспышку цвета клинка вдоль энергетического меча в момент включения.
/// </summary>
/// <remarks>
/// Включение определяется по смене внешнего вида: её получают все клиенты, а не только владелец меча.
/// </remarks>
public sealed partial class EnergySwordParticleSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private ParticleVisualAnchorSystem _anchors = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<EnergySwordComponent> _swordQuery = default!;
    [Dependency] private EntityQuery<ToggleableVisualsComponent> _toggleVisualsQuery = default!;

    /// <summary>Сколько уровней вложенности проверяется при поиске держащего меч.</summary>
    private const int HolderSearchDepth = 4;

    /// <summary>Сколько точек вдоль клинка получают свою вспышку.</summary>
    private const int MaxIgnitionSamples = 6;

    private readonly Dictionary<EntityUid, HeldBladeVisual> _heldBlades = [];

    // Последнее известное состояние клинка: вспышка нужна только при переходе из выключенного во включённое.
    private readonly Dictionary<EntityUid, bool> _enabled = [];
    private readonly List<string> _layerKeys = [];
    private readonly List<Vector2> _ignitionOffsets = new(MaxIgnitionSamples);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergySwordParticleVisualsComponent, HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
        SubscribeLocalEvent<EnergySwordParticleVisualsComponent, AppearanceChangeEvent>(OnAppearanceChanged,
            after: [typeof(ToggleableVisualsSystem)]);
        SubscribeLocalEvent<EnergySwordParticleVisualsComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _heldBlades.Clear();
        _enabled.Clear();
    }

    private void OnHeldVisualsUpdated(Entity<EnergySwordParticleVisualsComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        _toggleVisualsQuery.TryComp(ent, out var visuals);
        ParticleToggleLayers.CollectToggleLayers(visuals, args.RevealedLayers, _layerKeys);

        if (_layerKeys.Count == 0)
            _heldBlades.Remove(ent);
        else
            _heldBlades[ent] = new HeldBladeVisual(args.User, _layerKeys.ToArray());
    }

    private void OnAppearanceChanged(Entity<EnergySwordParticleVisualsComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!_appearance.TryGetData<bool>(ent, ToggleableVisuals.Enabled, out var enabled, args.Component))
            return;

        // Первое состояние только запоминается: меч мог войти в зону видимости уже включённым.
        var known = _enabled.TryGetValue(ent, out var wasEnabled);
        _enabled[ent] = enabled;

        if (known && !wasEnabled && enabled)
            PlayIgnition(ent);
    }

    private void OnShutdown(Entity<EnergySwordParticleVisualsComponent> ent, ref ComponentShutdown args)
    {
        _heldBlades.Remove(ent);
        _enabled.Remove(ent);
    }

    private void PlayIgnition(Entity<EnergySwordParticleVisualsComponent> weapon)
    {
        var source = GetVisualSource(weapon);
        var sourceCoordinates = _transform.GetMapCoordinates(source);
        var tint = ParticleColorHelper.EnsureVisible(
            _swordQuery.CompOrNull(weapon)?.ActivatedColor ?? Color.White);

        CollectBladeOffsets(weapon, source);
        if (_ignitionOffsets.Count == 0)
        {
            // Слой клинка не найден: одна вспышка у рук держащего или в центре лежащего меча.
            _ignitionOffsets.Add(source == weapon.Owner
                ? Vector2.Zero
                : _anchors.GetOffset(source, ParticleVisualAnchor.Hands));
        }

        foreach (var offset in _ignitionOffsets)
        {
            var direction = offset.LengthSquared() > 0.0001f
                ? offset
                : _anchors.GetFacingWorldDirection(source);
            _orchestra.PlayAt(
                new ParticleOrchestraSpecifier(weapon.Comp.IgnitionOrchestra)
                {
                    ColorOverride = tint,
                    SpawnOffset = offset,
                },
                sourceCoordinates,
                source,
                movement: direction);
        }
    }

    // Точки берутся по непрозрачным пикселям слоя клинка: в руке — на спрайте держащего, на земле — на самом мече.
    private void CollectBladeOffsets(EntityUid weapon, EntityUid source)
    {
        _ignitionOffsets.Clear();
        if (!_spriteQuery.TryComp(source, out var sprite))
            return;

        if (source == weapon)
        {
            var layer = _toggleVisualsQuery.CompOrNull(weapon)?.SpriteLayer;
            if (layer != null)
                _anchors.AddOpaqueLayerSampleOffsets((source, sprite), layer, _ignitionOffsets, MaxIgnitionSamples);

            return;
        }

        if (!_heldBlades.TryGetValue(weapon, out var held) || held.Holder != source)
            return;

        for (var index = 0; index < held.LayerKeys.Length; index++)
        {
            var remainingSamples = MaxIgnitionSamples - _ignitionOffsets.Count;
            if (remainingSamples <= 0)
                break;

            // Оставшиеся точки делятся поровну между оставшимися слоями.
            _anchors.AddOpaqueLayerSampleOffsets(
                (source, sprite),
                held.LayerKeys[index],
                _ignitionOffsets,
                Math.Max(1, remainingSamples / (held.LayerKeys.Length - index)));
        }
    }

    private EntityUid GetVisualSource(EntityUid weapon)
    {
        var current = weapon;
        for (var depth = 0; depth < HolderSearchDepth; depth++)
        {
            var parent = _transform.GetParentUid(current);
            if (!parent.IsValid() || parent == current)
                break;

            if (_handsQuery.HasComp(parent))
                return parent;

            current = parent;
        }

        return weapon;
    }

    private readonly record struct HeldBladeVisual(EntityUid Holder, string[] LayerKeys);
}
