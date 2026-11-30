using Content.Client.Mech;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mech;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Выбирает заводные спрайты для рабочего, открытого и сломанного меха.
/// </summary>
public sealed partial class ClockworkMechVisualizerSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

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
            after: [typeof(MechSystem)]);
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
}
