using Robust.Client.UserInterface.Controls;

namespace Content.Client.Robotics.UI;

public sealed partial class RoboticsConsoleWindow
{
    private readonly Button _lockBorg = new();
    public Action<string>? OnLockPressed;

    private void InitializeLockdown()
    {
        DangerZone.AddChild(_lockBorg);
        _lockBorg.OnPressed += _ =>
        {
            if (_selected != null)
                OnLockPressed?.Invoke(_selected);
        };
    }

    private void UpdateLockdown(bool locked)
    {
        _lockBorg.Text = Loc.GetString(locked ? "station-ai-unlock" : "station-ai-lock");
        _lockBorg.Disabled = !_allowBorgControl;
    }
}
