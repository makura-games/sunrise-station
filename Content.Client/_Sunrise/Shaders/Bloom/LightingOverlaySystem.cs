using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Sunrise.Shaders.Bloom;

/// <summary>
/// Collects compatible lights and supplies their state to the bloom overlays.
/// </summary>
public sealed partial class LightingOverlaySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private BloomOverlayTreeSystem _bloomTree = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TransformSystem _transform = default!;

    [Dependency] private EntityQuery<PointLightComponent> _pointLightQuery = default!;
    private PointLightingOverlay? _bloomOverlay;
    private readonly Dictionary<MapId, float> _previews = new();
    private bool _enabled;
    private float _bloomStrength = 0.7f;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configuration, SunriseCCVars.LightBloomEnabled, OnBloomEnabledChanged, true);
        Subs.CVar(_configuration, SunriseCCVars.LightBloomStrength, OnBloomStrengthChanged, true);
    }

    public override void Shutdown()
    {
        _previews.Clear();
        RemoveOverlay();
        base.Shutdown();
    }

    private void RemoveOverlay()
    {
        if (_bloomOverlay == null)
            return;

        _overlay.RemoveOverlay(_bloomOverlay);
        _bloomOverlay.Dispose();
        _bloomOverlay = null;
    }

    internal bool SetPreviewStrength(MapId map, float value)
    {
        var strength = Math.Clamp(value, 0f, 1f);
        if (_previews.TryGetValue(map, out var current) && current == strength)
            return false;

        _previews[map] = strength;
        UpdateOverlay();
        return true;
    }

    internal void RemovePreview(MapId map)
    {
        if (_previews.Remove(map))
            UpdateOverlay();
    }

    internal float GetStrength(MapId map)
    {
        return _previews.GetValueOrDefault(map, _enabled ? _bloomStrength : 0f);
    }

    private void OnBloomEnabledChanged(bool isEnabled)
    {
        _enabled = isEnabled;
        UpdateOverlay();
    }

    private void UpdateOverlay()
    {
        if (!_enabled && _previews.Count == 0)
        {
            RemoveOverlay();
            return;
        }

        if (_bloomOverlay != null)
            return;

        _bloomOverlay = new PointLightingOverlay(
            _bloomTree,
            ProtoMan,
            _sprite,
            _transform,
            _pointLightQuery,
            (int) DrawDepth.Effects,
            0.8f,
            0.05f,
            GetStrength);
        _overlay.AddOverlay(_bloomOverlay);
    }

    private void OnBloomStrengthChanged(float strength)
    {
        _bloomStrength = Math.Clamp(strength, 0f, 1f);
    }
}
