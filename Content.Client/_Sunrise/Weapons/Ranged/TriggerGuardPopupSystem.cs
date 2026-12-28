using Content.Shared._Sunrise.Electrocution;
using Content.Shared.Popups;
using Robust.Client.GameObjects;
using Robust.Client.GameStates;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Weapons.Ranged;

/// <summary>Показывает предупреждение о слишком толстых пальцах один раз за нажатие кнопки огня.</summary>
public sealed partial class TriggerGuardPopupSystem : EntitySystem
{
    [Dependency] private IClientGameStateManager _state = default!;
    [Dependency] private IInputManager _inputManager = default!;
    [Dependency] private InputSystem _inputSystem = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private readonly HashSet<BoundKeyFunction> _reportedBlockedFireKeys = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TriggerGuardShotBlockedEvent>(OnTriggerGuardShotBlocked);
        _inputManager.KeyBindStateChanged += OnShotKeyBindStateChanged;
    }

    public override void Shutdown()
    {
        _inputManager.KeyBindStateChanged -= OnShotKeyBindStateChanged;
        base.Shutdown();
    }

    internal bool RequestServerPopup(BoundKeyFunction key)
    {
        return !_state.IsPredictionEnabled && _reportedBlockedFireKeys.Add(key);
    }

    private void OnTriggerGuardShotBlocked(ref TriggerGuardShotBlockedEvent args)
    {
        if (_player.LocalEntity != args.User || !_timing.IsFirstTimePredicted)
            return;

        var key = args.PrimaryFire ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;
        if (_inputSystem.CmdStates.GetState(key) == BoundKeyState.Down && !_reportedBlockedFireKeys.Add(key))
            return;

        _popup.PopupEntity(Loc.GetString("gun-Insulated-gloves"), args.User, args.User);
    }

    private void OnShotKeyBindStateChanged(ViewportBoundKeyEventArgs args)
    {
        if (args.KeyEventArgs.State == BoundKeyState.Up)
            _reportedBlockedFireKeys.Remove(args.KeyEventArgs.Function);
    }
}
