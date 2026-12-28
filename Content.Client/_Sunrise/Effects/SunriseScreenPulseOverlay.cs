using System.Numerics;
using Content.Client.Viewport;
using Content.Shared._Sunrise.Effects;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Effects;

/// <summary>Масштабирует параметры шейдера плавной огибающей короткого экранного импульса.</summary>
public sealed partial class SunriseScreenPulseOverlay : Overlay
{
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IEyeManager _eyes = default!;
    private readonly ShaderInstance _shader;
    private readonly Dictionary<string, float> _parameters;
    private readonly float _duration;
    private float _remaining;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;
    public bool Finished => _remaining <= 0;

    public SunriseScreenPulseOverlay(ShaderPrototype shader, SunriseScreenPulseEvent ev)
    {
        IoCManager.InjectDependencies(this);
        _shader = shader.InstanceUnique();
        _parameters = new Dictionary<string, float>(ev.Parameters);
        _duration = Math.Max(0.01f, ev.Duration);
        _remaining = _duration;
    }

    protected override void FrameUpdate(FrameEventArgs args) => _remaining = Math.Max(0, _remaining - args.DeltaSeconds);

    protected override bool BeforeDraw(in OverlayDrawArgs args)
        => !Finished && _state.CurrentState is IMainViewportState && args.Viewport.Eye is { } eye && eye == _eyes.CurrentEye;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var strength = MathF.Sin(MathF.PI * Math.Clamp(1 - _remaining / _duration, 0, 1));
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);

        foreach (var (name, value) in _parameters)
            _shader.SetParameter(name, value * strength);

        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
    }

    protected override void DisposeBehavior()
    {
        _shader.Dispose();
        base.DisposeBehavior();
    }
}
