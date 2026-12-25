using Content.Client._Sunrise.Particles;
using Content.Client._Sunrise.Shaders.PostProcess;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Options.UI;

internal sealed class GraphicsPreview : IDisposable
{
    internal readonly ScreenPostProcessOverlay Post = new()
    {
        Preview = true,
        PreviewHeatSource = SettingsPreviewSystem.GrillPosition,
    };
    internal readonly LightTonemapOverlay Tonemap = new();
    internal readonly GlobalIlluminationOverlay Gi = new() { Preview = true };
    internal readonly ActiveEmitter Steam;
    internal readonly Overlay[] Overlays;
    private readonly ParticleSystem _particles;
    private readonly ParticleOverlay _particleOverlay;

    public GraphicsPreview(IEntityManager entities, MapId map)
    {
        _particles = entities.System<ParticleSystem>();
        Steam = _particles.CreateSteamPreview(new MapCoordinates(SettingsPreviewSystem.GrillPosition, map));
        _particleOverlay = new ParticleOverlay([Steam]);
        Overlays = [Post.LightSource, Gi, Tonemap, _particleOverlay, Post];
    }

    public void Update(float dt)
    {
        _particles.UpdateSteamPreview(Steam, Math.Min(dt, 0.1f));
        Post.PreviewImpact *= MathF.Exp(-dt / ScreenImpactSystem.AberrationFade);
        if (Post.PreviewImpact < 0.001f)
            Post.PreviewImpact = 0f;
    }

    public void Dispose()
    {
        _particleOverlay.Dispose();
        Gi.Dispose();
        Tonemap.Dispose();
        // Постобработка также освобождает свой слой источников света.
        Post.Dispose();
    }
}
