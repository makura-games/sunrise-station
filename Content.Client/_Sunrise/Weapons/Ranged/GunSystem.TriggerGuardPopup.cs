using System.Collections.Generic;
using Content.Shared._Sunrise.Electrocution;
using Robust.Client.Input;
using Robust.Shared.Input;

// ReSharper disable once CheckNamespace
namespace Content.Client.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    private readonly HashSet<BoundKeyFunction> _reportedBlockedFireKeys = new();

    public override void Shutdown()
    {
        _inputManager.KeyBindStateChanged -= OnShotKeyBindStateChanged;
        base.Shutdown();
    }

    private void OnTriggerGuardShotBlocked(ref TriggerGuardShotBlockedEvent args)
    {
        if (_player.LocalEntity != args.User || !Timing.IsFirstTimePredicted)
            return;

        var key = args.PrimaryFire ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;
        if (_inputSystem.CmdStates.GetState(key) == BoundKeyState.Down && !_reportedBlockedFireKeys.Add(key))
            return;

        PopupSystem.PopupEntity(Loc.GetString("gun-Insulated-gloves"), args.User, args.User);
    }

    private void OnShotKeyBindStateChanged(ViewportBoundKeyEventArgs args)
    {
        if (args.KeyEventArgs.State == BoundKeyState.Up)
            _reportedBlockedFireKeys.Remove(args.KeyEventArgs.Function);
    }
}
