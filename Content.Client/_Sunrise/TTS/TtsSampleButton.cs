using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.TTS;

public sealed partial class TtsSampleButton : Button
{
    [Dependency] private IEntityManager _entities = default!;

    private string? _originalText;
    private int _seconds;
    private bool _pressed;
    public bool Available { get; set; } = true;

    public TtsSampleButton()
    {
        IoCManager.InjectDependencies(this);
        OnPressed += _ => _pressed = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var seconds = _entities.TrySystem<TTSSystem>(out var tts) ? tts.SampleCooldownSeconds : 0;
        Disabled = !Available || seconds > 0;
        if (!_pressed)
            return;

        if (seconds == 0)
        {
            if (_seconds > 0)
                Text = _originalText;
            _pressed = false;
        }
        else if (seconds != _seconds)
        {
            if (_seconds == 0)
                _originalText = Text;
            Text = Loc.GetString("sunrise-settings-tts-speaking", ("seconds", seconds));
        }

        _seconds = seconds;
    }
}
