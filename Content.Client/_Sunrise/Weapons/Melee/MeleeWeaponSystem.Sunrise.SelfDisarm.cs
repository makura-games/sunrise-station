using Content.Client.Gameplay;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Input;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Client.Weapons.Melee;

public sealed partial class MeleeWeaponSystem
{
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private SharedHandsSystem _selfDisarmHands = default!;
    private bool _secondaryHeld;

    internal bool UpdateSecondaryPress(BoundKeyState state)
    {
        var pressed = state == BoundKeyState.Down && !_secondaryHeld;
        _secondaryHeld = state == BoundKeyState.Down;
        return pressed;
    }

    // ПКМ по себе поглощаем и при удержании, чтобы не начать широкий удар после сброса.
    private bool TrySelfDisarm(EntityUid user, MapCoordinates mouse, bool pressed)
    {
        if (mouse.MapId == MapId.Nullspace || _stateManager.CurrentState is not GameplayStateBase screen
            || screen.GetClickedEntity(mouse) != user)
            return false;

        var held = _selfDisarmHands.GetActiveItem(user);
        if (pressed && held is { } item && CanSelfDisarm(user) && (!_guns.TryGetGun(user, out var gun) || gun.Comp.UseKey))
            RaisePredictiveEvent(new DisarmAttackEvent(GetNetEntity(user), GetNetCoordinates(Transform(user).Coordinates), GetNetEntity(item)));

        return true;
    }
}
