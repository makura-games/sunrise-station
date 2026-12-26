using System.Numerics;
using Content.Client.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Плавно сжимает карту света выше колена, чтобы перекрывающиеся лампы не выжигали цвета спрайтов.
/// </summary>
/// <remarks>
/// Работает в <see cref="OverlaySpace.WorldSpaceBelowWorld"/>: карта света уже построена, мир ещё не нарисован.
/// Копия во float-текстуру нужна, чтобы не читать и не писать одну и ту же текстуру.
/// Без сжатия свет у ламп выше 1, и <see cref="ScreenPostProcessOverlay"/> не находит у них свечения.
/// </remarks>
public sealed partial class LightTonemapOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CopyShader = "SunriseLightTonemapCopy";
    private static readonly ProtoId<ShaderPrototype> TonemapShader = "SunriseLightTonemap";

    private const float MinRollOff = 0.01f;

    // Колено, при котором сжатие фактически выключено и остаётся только усиление света.
    private const float NoRollOff = 1000f;

    public const float MinLightBoost = 1f;
    public const float MaxLightBoost = 1.3f;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private ILightManager _lightManager = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    private readonly OverlayResourceCache<CachedResources> _resources = new();
    private readonly ShaderInstance _copyShader;
    private readonly ShaderInstance _tonemapShader;
    private readonly EntityQuery<MapComponent> _mapQuery;

    // Ставится, если нельзя создать float-цель: тогда в карте света и так нет значений выше 1.
    private bool _unsupported;

    public bool RollOff;
    public float Boost = 1f;
    public float Exposure = 1f;
    public float Knee;
    public float MaxLight;

    public LightTonemapOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = -150;

        _copyShader = _proto.Index(CopyShader).InstanceUnique();
        _tonemapShader = _proto.Index(TonemapShader).InstanceUnique();
        _mapQuery = _entMan.GetEntityQuery<MapComponent>();
    }

    public bool Wanted => RollOff || Boost > MinLightBoost;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var eye = args.Viewport.Eye;
        if (_unsupported || !Wanted || eye == null || !eye.DrawLight || !_lightManager.Enabled || !_lightManager.DrawLighting)
            return false;

        return _mapQuery.TryComp(args.MapUid, out var map) && map.LightingEnabled;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var viewport = args.Viewport;
        var target = viewport.LightRenderTarget;
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());

        if (res.Copy?.Size != target.Size)
        {
            res.Copy?.Dispose();
            res.Copy = null;

            try
            {
                res.Copy = _clyde.CreateRenderTarget(target.Size,
                    new RenderTargetFormatParameters(RenderTargetColorFormat.R11FG11FB10F),
                    name: "sunrise-light-tonemap-copy");
            }
            catch (Exception e)
            {
                _unsupported = true;
                _log.GetSawmill("light").Warning($"Light tonemapping disabled, can't create a float render target: {e.Message}");
                return;
            }
        }

        // Карта света может быть меньше вьюпорта.
        var lightScale = target.Size / (Vector2) viewport.Size;
        var matrix = target.GetWorldToLocalMatrix(viewport.Eye!, viewport.RenderScale * lightScale);
        var bounds = args.WorldBounds.Enlarged(1f);
        var targetSize = (Vector2) target.Size;
        var handle = args.WorldHandle;
        var copy = res.Copy;

        float exposure, maxLight, knee;
        if (RollOff)
        {
            exposure = Exposure * Boost;
            maxLight = MathF.Max(MaxLight, MinRollOff);
            knee = Math.Clamp(Knee, 0f, maxLight - MinRollOff);
        }
        else
        {
            exposure = Boost;
            knee = NoRollOff;
            maxLight = NoRollOff + 1f;
        }

        _copyShader.SetParameter("targetSize", targetSize);
        _tonemapShader.SetParameter("targetSize", targetSize);
        _tonemapShader.SetParameter("exposure", exposure);
        _tonemapShader.SetParameter("knee", knee);
        _tonemapShader.SetParameter("maxLight", maxLight);

        handle.RenderInRenderTarget(copy,
            () =>
            {
                handle.UseShader(_copyShader);
                handle.SetTransform(matrix);
                handle.DrawTextureRect(target.Texture, bounds);
            },
            null);

        handle.RenderInRenderTarget(target,
            () =>
            {
                handle.UseShader(_tonemapShader);
                handle.SetTransform(matrix);
                handle.DrawTextureRect(copy.Texture, bounds);
            },
            null);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();
        _copyShader.Dispose();
        _tonemapShader.Dispose();
        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? Copy;

        public void Dispose()
        {
            Copy?.Dispose();
            Copy = null;
        }
    }
}
