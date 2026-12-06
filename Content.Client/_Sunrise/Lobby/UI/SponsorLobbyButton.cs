using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Lobby.UI;

/// <summary>
///     Уникальная кнопка открытия панели спонсора в лобби.
/// </summary>
/// <remarks>
///     Голографическая капсула (полупрозрачная заливка, яркий контур, свечение) и блеск рисуются одним шейдером,
///     поэтому style box кнопки пустой.
///     Состояния наведения и нажатия меняются плавно. Пока курсор над кнопкой, блеск повторяется
///     с паузой <see cref="SweepRepeatDelay"/>; нажатие гасит текущий проход.
/// </remarks>
public sealed partial class SponsorLobbyButton : Button
{
    private static readonly ProtoId<ShaderPrototype> ButtonShader = "SunriseSponsorButton";

    private const float GlowMargin = 4f;
    private const float FillAlpha = 0.55f;
    private const float HoverFadeSeconds = 0.14f;
    private const float PressFadeSeconds = 0.08f;
    private const float SweepDuration = 1.1f;
    private const float SweepRepeatDelay = 2f;

    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly ShaderInstance _shader;
    private float _hover;
    private float _press;

    // Время с начала текущего прохода блеска в секундах; null, если блеск не идёт.
    private float? _sweepTime;

    public SponsorLobbyButton()
    {
        IoCManager.InjectDependencies(this);

        _shader = _prototype.Index(ButtonShader).InstanceUnique();
        _shader.SetParameter("fillColor", SciFiPalette.PanelBackgroundDark.WithAlpha(FillAlpha));
        _shader.SetParameter("accentColor", SciFiPalette.Accent);
        _shader.SetParameter("sweepColor", SciFiPalette.Text);

        // Поля под свечение входят в отступы контента, чтобы иконка и текст оставались внутри капсулы.
        StyleBoxOverride = new StyleBoxEmpty
        {
            ContentMarginLeftOverride = GlowMargin + 18f,
            ContentMarginRightOverride = GlowMargin + 16f,
            ContentMarginTopOverride = GlowMargin + 4f,
            ContentMarginBottomOverride = GlowMargin + 4f,
        };
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var hovered = IsHovered && !Disabled;
        var pressed = DrawMode == DrawModeEnum.Pressed;

        _hover = MoveTowards(_hover, hovered ? 1f : 0f, args.DeltaSeconds / HoverFadeSeconds);
        _press = MoveTowards(_press, pressed ? 1f : 0f, args.DeltaSeconds / PressFadeSeconds);

        UpdateSweep(args.DeltaSeconds, hovered && !pressed);
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();

        // Нажатие гасит идущий проход: следующий начнётся только после паузы.
        if (DrawMode == DrawModeEnum.Pressed && _sweepTime < SweepDuration)
            _sweepTime = SweepDuration;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        UIBox2 box = PixelSizeBox;
        if (box.Width <= 0f || box.Height <= 0f)
            return;

        var sweepProgress = _sweepTime is { } time && time < SweepDuration
            ? EaseInOutSine(time / SweepDuration)
            : -1f;

        _shader.SetParameter("size", box.Size);
        _shader.SetParameter("glowMargin", GlowMargin * UIScale);
        _shader.SetParameter("hover", _hover);
        _shader.SetParameter("press", _press);
        _shader.SetParameter("disabled", Disabled ? 1f : 0f);
        _shader.SetParameter("sweepProgress", sweepProgress);

        handle.UseShader(_shader);
        handle.DrawRect(box, Color.White);
        handle.UseShader(null);
    }

    private void UpdateSweep(float frameTime, bool canSweep)
    {
        if (Disabled)
        {
            _sweepTime = null;
            return;
        }

        if (_sweepTime is not { } time)
        {
            if (canSweep)
                _sweepTime = 0f;

            return;
        }

        time += frameTime;

        if (time < SweepDuration)
        {
            _sweepTime = time;
            return;
        }

        // Проход закончился: без курсора блеск гаснет, с курсором ждёт паузу и запускается заново.
        if (!IsHovered)
            _sweepTime = null;
        else if (canSweep && time >= SweepDuration + SweepRepeatDelay)
            _sweepTime = 0f;
        else
            _sweepTime = time;
    }

    private static float MoveTowards(float value, float target, float step)
    {
        return value < target
            ? Math.Min(value + step, target)
            : Math.Max(value - step, target);
    }

    private static float EaseInOutSine(float value)
    {
        return (1f - MathF.Cos(Math.Clamp(value, 0f, 1f) * MathF.PI)) * 0.5f;
    }
}
