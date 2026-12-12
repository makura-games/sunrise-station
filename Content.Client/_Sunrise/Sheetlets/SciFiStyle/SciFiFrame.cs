using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Sheetlets.SciFiStyle;

/// <summary>
///     Декоративная sci-fi сетка внутри рамки окна. Рисуется одним прямоугольником через шейдер.
/// </summary>
public sealed partial class SciFiFrame : Control
{
    private static readonly ProtoId<ShaderPrototype> GridShader = "SunriseSciFiGrid";

    /// <summary>
    ///     Шаг сетки в виртуальных пикселях UI.
    /// </summary>
    private const int StepScale = 56;

    private const float GridAlpha = 0.22f;

    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly ShaderInstance _shader;

    public SciFiFrame()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototype.Index(GridShader).InstanceUnique();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        UIBox2 box = PixelSizeBox;
        if (box.Width <= 0f || box.Height <= 0f)
            return;

        _shader.SetParameter("size", box.Size);
        _shader.SetParameter("gridStep", StepScale * UIScale);
        _shader.SetParameter("inset", SunriseStyleClass.SciFiFramePatchMargin * UIScale);

        handle.UseShader(_shader);
        handle.DrawRect(box, SciFiPalette.BorderDim.WithAlpha(GridAlpha));
        handle.UseShader(null);
    }
}
