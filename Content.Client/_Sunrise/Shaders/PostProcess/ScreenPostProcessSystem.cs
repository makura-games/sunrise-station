using Content.Client.Administration.Managers;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Держит оверлеи постобработки, тонмаппинга и отражённого света и передаёт им настройки.
/// </summary>
public sealed partial class ScreenPostProcessSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlay = default!;

    private ScreenPostProcessOverlay _postProcess = default!;
    private LightTonemapOverlay _tonemap = default!;
    private GlobalIlluminationOverlay _gi = default!;

    private bool _bloomOn, _scotopicOn, _vignetteOn, _grainOn, _dustOn, _hazeOn, _glossOn, _softFovOn;
    private float _bloomStrength, _scotopicStrength, _vignetteStrength, _grainStrength, _dustStrength, _hazeStrength, _glossStrength,
        _softFovStrength;

    private bool _heatDistortionDisabled;
    private int _giDebug;

    public override void Initialize()
    {
        base.Initialize();

        _postProcess = new ScreenPostProcessOverlay();
        _overlay.AddOverlay(_postProcess.LightSource);
        _tonemap = new LightTonemapOverlay();
        _gi = new GlobalIlluminationOverlay();
        _overlay.AddOverlay(_postProcess);
        _overlay.AddOverlay(_tonemap);
        _overlay.AddOverlay(_gi);

        Subs.CVar(_cfg, SunriseCCVars.LightBloomEnabled, v => { _bloomOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.LightBloomStrength, v => { _bloomStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.ScotopicVision, v => { _scotopicOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.ScotopicVisionStrength, v => { _scotopicStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.Vignette, v => { _vignetteOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.VignetteStrength, v => { _vignetteStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.FilmGrain, v => { _grainOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.FilmGrainStrength, v => { _grainStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.DustMotes, v => { _dustOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.DustMotesStrength, v => { _dustStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.HeatHaze, v => { _hazeOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.HeatHazeStrength, v => { _hazeStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, CCVars.DisableHeatDistortion, v => { _heatDistortionDisabled = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.FloorGloss, v => { _glossOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.FloorReflections, v => _postProcess.FloorReflections = v, true);
        Subs.CVar(_cfg, SunriseCCVars.FloorGlossStrength, v => { _glossStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.SoftFov, v => { _softFovOn = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.SoftFovStrength, v => { _softFovStrength = v; UpdateStrengths(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.ScreenBrightness, v => _postProcess.Brightness = v, true);
        Subs.CVar(_cfg, SunriseCCVars.LightBloomThreshold, v => _postProcess.BloomThreshold = v, true);
        Subs.CVar(_cfg, SunriseCCVars.LightBloomRadius, v => _postProcess.BloomRadius = v, true);

        Subs.CVar(_cfg, SunriseCCVars.LightTonemap, v => _tonemap.RollOff = v, true);
        Subs.CVar(_cfg, SunriseCCVars.LightTonemapExposure, v => _tonemap.Exposure = v, true);
        Subs.CVar(_cfg, SunriseCCVars.LightTonemapKnee, v => _tonemap.Knee = v, true);
        Subs.CVar(_cfg, SunriseCCVars.LightTonemapMax, v => _tonemap.MaxLight = v, true);
        Subs.CVar(_cfg,
            SunriseCCVars.LightBoost,
            v => _tonemap.Boost = Math.Clamp(v, LightTonemapOverlay.MinLightBoost, LightTonemapOverlay.MaxLightBoost),
            true);

        Subs.CVar(_cfg, SunriseCCVars.GlobalIllumination, v => _gi.Enabled = _postProcess.GiEnabled = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationEmission, v => _postProcess.GiEmission = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationStarlight, v => _gi.Starlight = _postProcess.GiStarlight = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationSurfaceColor, v => _gi.SurfaceColor = _postProcess.GiSurfaceColor = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationDebug, v => { _giDebug = v; UpdateGiDebug(); }, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationResolution, v => _gi.Resolution = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationTemporal, v => _gi.Temporal = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationDistance, v => _gi.Distance = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationRays, v => _gi.Rays = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationStrength, v => _gi.Strength = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationBlur, v => _gi.Blur = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationSurfaceTint, v => _gi.SurfaceTint = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationFloorBounce, v => _gi.FloorBounce = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationEmissionStrength, v => _postProcess.GiEmissionStrength = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationEmissionThreshold, v => _postProcess.GiEmissionThreshold = v, true);
        Subs.CVar(_cfg, SunriseCCVars.GlobalIlluminationStarlightStrength, v => _postProcess.GiStarlightStrength = v, true);

        _admin.AdminStatusUpdated += UpdateGiDebug;
    }

    public override void Shutdown()
    {
        _admin.AdminStatusUpdated -= UpdateGiDebug;
        _overlay.RemoveOverlay(_postProcess.LightSource);
        _overlay.RemoveOverlay(_postProcess);
        _postProcess.Dispose();
        _overlay.RemoveOverlay(_tonemap);
        _tonemap.Dispose();
        _overlay.RemoveOverlay(_gi);
        _gi.Dispose();
        base.Shutdown();
    }

    private void UpdateStrengths()
    {
        _postProcess.Bloom = _bloomOn ? Math.Clamp(_bloomStrength, 0f, ScreenPostProcessOverlay.MaxBloom) : 0f;
        _postProcess.Scotopic = _scotopicOn ? Math.Clamp(_scotopicStrength, 0f, 1f) : 0f;
        _postProcess.Vignette = _vignetteOn ? Math.Clamp(_vignetteStrength, 0f, 1f) : 0f;
        _postProcess.Grain = _grainOn ? Math.Clamp(_grainStrength, 0f, 1f) : 0f;
        _postProcess.Dust = _dustOn ? Math.Clamp(_dustStrength, 0f, 1f) : 0f;
        _postProcess.Haze = _hazeOn && !_heatDistortionDisabled ? Math.Clamp(_hazeStrength, 0f, 1f) : 0f;
        _postProcess.Gloss = _glossOn ? Math.Clamp(_glossStrength, 0f, 1f) : 0f;
        _postProcess.SoftFov = _softFovOn ? Math.Clamp(_softFovStrength, 0f, 1f) * ScreenPostProcessOverlay.MaxSoftFov : 0f;
    }

    // Отладочный вид снимает темноту и рисует поверх FOV, а команда cvar доступна всем игрокам.
    private void UpdateGiDebug()
    {
        _gi.Debug = _postProcess.GiDebug = _admin.HasFlag(AdminFlags.Debug) ? _giDebug : 0;
    }
}
