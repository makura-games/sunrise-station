using Content.Client._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client.Silicons.Borgs;

public sealed partial class BorgSystem
{
    [Dependency] private IResourceCache _resourceCache = default!;

    private void InitializeClockworkEyes()
    {
        SubscribeLocalEvent<BorgChassisComponent, AfterAutoHandleStateEvent>(OnClockworkBorgState);
        SubscribeLocalEvent<BorgChassisComponent, ComponentShutdown>(OnClockworkBorgShutdown);
    }

    private void OnClockworkBorgState(Entity<BorgChassisComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_appearance.TryGetData<bool>(ent.Owner, ClockworkBorgVisuals.GoldEyes, out var gold) && gold)
            UpdateBorgAppearance((ent.Owner, ent.Comp, null, null));
    }

    private void OnClockworkBorgShutdown(Entity<BorgChassisComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            RestoreClockworkEyeRsi((ent.Owner, sprite), ent.Comp.HasMindState);
        else if (TryComp<ClockworkBorgEyeVisualStateComponent>(ent.Owner, out var visual))
        {
            visual.OriginalLayer = null;
            visual.OriginalRsi = null;
            visual.OverrideRsi = null;
            if (!TerminatingOrDeleted(ent.Owner))
                RemComp<ClockworkBorgEyeVisualStateComponent>(ent.Owner);
        }
    }

    private bool TrySetClockworkEyeSprite(Entity<SpriteComponent> ent, RSI.StateId state)
    {
        if (!_sprite.TryGetLayer(ent.AsNullable(), BorgVisualLayers.Light, out var layer, logMissing: false) ||
            layer.ActualRsi is not { } current)
        {
            return false;
        }

        if (!TryComp<ClockworkBorgEyesComponent>(ent.Owner, out var config))
            return false;

        var eyes = _resourceCache.GetResource<RSIResource>(config.RsiPath).RSI;
        var goldState = state;
        if (eyes.Size != current.Size || !eyes.TryGetState(goldState, out _))
        {
            RestoreClockworkEyeRsi(ent, state);
            return false;
        }

        var visual = EnsureComp<ClockworkBorgEyeVisualStateComponent>(ent.Owner);
        if (layer.RSI != eyes)
        {
            if (!ReferenceEquals(layer, visual.OriginalLayer) || layer.RSI != visual.OverrideRsi)
            {
                visual.OriginalLayer = layer;
                visual.OriginalRsi = layer.RSI;
            }
            visual.OverrideRsi = eyes;
            _sprite.LayerSetRsi(layer, eyes, goldState);
        }
        else
        {
            _sprite.LayerSetRsiState(layer, goldState);
        }

        return true;
    }

    private void RestoreClockworkEyeRsi(Entity<SpriteComponent> ent, RSI.StateId state)
    {
        if (!TryComp<ClockworkBorgEyeVisualStateComponent>(ent.Owner, out var visual))
            return;

        if (_sprite.TryGetLayer(ent.AsNullable(), BorgVisualLayers.Light, out var layer, logMissing: false) &&
            ReferenceEquals(layer, visual.OriginalLayer) && layer.RSI == visual.OverrideRsi)
        {
            _sprite.LayerSetRsi(layer, visual.OriginalRsi, state);
        }

        visual.OriginalLayer = null;
        visual.OriginalRsi = null;
        visual.OverrideRsi = null;
        if (!TerminatingOrDeleted(ent.Owner))
            RemComp<ClockworkBorgEyeVisualStateComponent>(ent.Owner);
    }
}
