using Content.Client._Sunrise.Effects;
using Content.Client.Mech;
using Robust.Client.Animations;
using Robust.Shared.Animations;
using Robust.Shared.Timing;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mech;
using Content.Shared.Coordinates;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Выбирает заводные спрайты для рабочего, открытого и сломанного меха.
/// </summary>
public sealed partial class ClockworkMechVisualizerSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private IGameTiming _timing = default!;
    private static readonly TimeSpan ConversionDuration = TimeSpan.FromSeconds(1.2);
    private readonly Dictionary<EntityUid, TimeSpan> _conversionTimes = new();
    private const string ConversionAnimation = "SunriseClockworkMechConversion";

    private enum ClockworkMechLayers : byte
    {
        Body,
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkMechComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkMechComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ClockworkMechComponent, AppearanceChangeEvent>(OnAppearanceChanged,
            after: [typeof(MechSystem)],
            before: [typeof(SunriseSpriteTintSystem)]);
    }

    private void OnStartup(Entity<ClockworkMechComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<ClockworkMechAppearanceComponent>(ent.Owner)
            && TryComp<AppearanceComponent>(ent.Owner, out var appearance))
        {
            _appearance.QueueUpdate(ent.Owner, appearance);
        }
    }

    private void OnShutdown(Entity<ClockworkMechComponent> ent, ref ComponentShutdown args)
    {
        _conversionTimes.Remove(ent);
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        if (_sprite.RemoveLayer((ent.Owner, sprite), ClockworkMechLayers.Body, logMissing: false)
            && _sprite.LayerMapTryGet((ent.Owner, sprite), MechVisualLayers.Base, out var baseLayer, false))
        {
            _sprite.LayerSetVisible((ent.Owner, sprite), baseLayer, true);
        }
    }

    private void OnAppearanceChanged(Entity<ClockworkMechComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite
            || !TryComp<ClockworkMechAppearanceComponent>(ent.Owner, out var appearance)
            || !_sprite.LayerMapTryGet((ent.Owner, sprite), MechVisualLayers.Base, out var baseLayer, false)
            || !_sprite.TryGetLayer((ent.Owner, sprite), baseLayer, out var originalLayer, false))
        {
            return;
        }

        if (args.TryGetData<TimeSpan>(ClockworkMechVisuals.ConversionTime, out var convertedAt) &&
            (!_conversionTimes.TryGetValue(ent, out var previous) || previous != convertedAt))
        {
            _conversionTimes[ent] = convertedAt;
            // Позднее появление меха в PVS не должно повторно проигрывать старое обращение.
            if (_timing.CurTime - convertedAt < TimeSpan.FromSeconds(0.6))
                PlayConversionEffect(ent, appearance);
        }

        var hasBodyLayer =
            _sprite.LayerMapTryGet((ent.Owner, sprite), ClockworkMechLayers.Body, out var bodyLayer, false);
        var hasCultSprites = appearance.BaseState != null;
        if (hasCultSprites && args.TryGetData<bool>(MechVisuals.Broken, out var broken) && broken)
        {
            // Отдельных заводных обломков нет: штатная система уже выбрала локальный спрайт поломки.
            _sprite.LayerSetVisible((ent.Owner, sprite), baseLayer, true);
            if (hasBodyLayer)
                _sprite.LayerSetVisible((ent.Owner, sprite), bodyLayer, false);
            return;
        }

        var state = appearance.BaseState;
        if (args.TryGetData<bool>(MechVisuals.Open, out var open) && open)
            state = appearance.OpenState ?? state;

        // Штатный слой сохраняет исходные цвет, RSI и состояния, включая результат покраски.
        var layerData = originalLayer.ToPrototypeData();
        layerData.Visible = true;
        if (state != null)
        {
            layerData.RsiPath = state.RsiPath.ToString();
            layerData.State = state.RsiState.ToString();
        }
        else
        {
            layerData.RsiPath = _sprite.LayerGetEffectiveRsi((ent.Owner, sprite), baseLayer)?.Path.ToString();
            layerData.Color *= appearance.FallbackTint;
        }

        if (hasBodyLayer)
            _sprite.LayerSetData((ent.Owner, sprite), bodyLayer, layerData);
        else
        {
            bodyLayer = _sprite.AddLayer((ent.Owner, sprite), layerData, baseLayer + 1);
            _sprite.LayerMapSet((ent.Owner, sprite), ClockworkMechLayers.Body, bodyLayer);
        }

        _sprite.LayerSetVisible((ent.Owner, sprite), baseLayer, false);
    }

    private void PlayConversionEffect(EntityUid mech, ClockworkMechAppearanceComponent appearance)
    {
        var effect = SpawnAttachedTo(appearance.ConversionEffect, mech.ToCoordinates());
        if (!TryComp<SpriteComponent>(effect, out var sprite))
        {
            QueueDel(effect);
            return;
        }

        // Разводим вспышки искр по времени, используя готовые кадры RSI.
        if (_sprite.LayerMapTryGet((effect, sprite), "rightSparks", out var rightSparks, false))
            _sprite.LayerSetAnimationTime((effect, sprite), rightSparks, 0.2f);
        _animation.Play(effect,
            new Animation
            {
                Length = ConversionDuration,
                AnimationTracks =
                {
                    new AnimationTrackComponentProperty
                    {
                        ComponentType = typeof(SpriteComponent),
                        Property = nameof(SpriteComponent.Color),
                        KeyFrames =
                        {
                            new AnimationTrackProperty.KeyFrame(Color.White.WithAlpha(0f), 0f),
                            new AnimationTrackProperty.KeyFrame(Color.White, 0.08f),
                            new AnimationTrackProperty.KeyFrame(Color.White, 0.42f),
                            new AnimationTrackProperty.KeyFrame(Color.White.WithAlpha(0f), 0.7f),
                        },
                    },
                },
            },
            ConversionAnimation);
    }
}
