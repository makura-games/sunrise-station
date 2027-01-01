using System.Diagnostics.CodeAnalysis;
using Content.Client.Gameplay;
using Content.Shared.Weapons.Melee;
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

    private bool TryPrepareMeleeInput(EntityUid user, out EntityUid weaponUid,
        [NotNullWhen(true)] out MeleeWeaponComponent? weapon, out bool secondaryPressed)
    {
        // Запоминаем нажатие и в тиках, когда атака недоступна.
        secondaryPressed = UpdateSecondaryPress(_inputSystem.CmdStates.GetState(EngineKeyFunctions.UseSecondary));
        if (TryGetWeapon(user, out weaponUid, out weapon))
            return true;

        if (secondaryPressed && CombatMode.IsInCombatMode(user) && Blocker.CanAttack(user))
            TrySelfDisarm(user, _eyeManager.PixelToMap(_inputManager.MouseScreenPosition), secondaryPressed);

        return false;
    }

    internal bool UpdateSecondaryPress(BoundKeyState state)
    {
        var pressed = state == BoundKeyState.Down && !_secondaryHeld;
        _secondaryHeld = state == BoundKeyState.Down;
        return pressed;
    }

    // ПКМ по себе поглощаем и при удержании, чтобы не начать широкий удар после сброса.
    private bool TrySelfDisarm(EntityUid user, MapCoordinates mouse, bool pressed)
    {
        if (!HasActiveStyle(user) || mouse.MapId == MapId.Nullspace || _stateManager.CurrentState is not GameplayStateBase screen
            || screen.GetClickedEntity(mouse) != user)
            return false;

        var held = _selfDisarmHands.GetActiveItem(user);
        if (pressed && CanSelfDisarm(user) && (!_guns.TryGetGun(user, out var gun) || gun.Comp.UseKey))
        {
            var coordinates = GetNetCoordinates(Transform(user).Coordinates);
            RaisePredictiveEvent(held is { } item
                ? new DisarmAttackEvent(GetNetEntity(user), coordinates, GetNetEntity(item))
                : new DisarmAttackEvent(GetNetEntity(user), coordinates));
        }

        return true;
    }
}
