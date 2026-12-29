using Robust.Client.Graphics;

namespace Content.Client._Sunrise.Overlays;

// Эффекты игрока и его интерфейс относятся только к активной камере.
// Проверяем до копирования экранной текстуры и очистки буфера в Clyde.
public abstract class PlayerViewOverlay : Overlay
{
    private readonly IEyeManager _eyes = IoCManager.Resolve<IEyeManager>();

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye == _eyes.CurrentEye;
    }
}
