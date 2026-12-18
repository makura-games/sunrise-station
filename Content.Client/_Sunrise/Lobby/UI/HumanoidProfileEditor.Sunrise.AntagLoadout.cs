using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private const string AntagLoadoutPrefix = "Antag";

    private void SetupAntagLoadoutButton(AntagPrototype antag, Button loadoutButton)
    {
        var roleLoadoutId = $"{AntagLoadoutPrefix}{antag.ID}";
        if (!_prototypeManager.TryIndex<RoleLoadoutPrototype>(roleLoadoutId, out var roleLoadoutProto))
            return;

        loadoutButton.Disabled = false;
        loadoutButton.OnPressed += _ =>
        {
            if (Profile == null)
                return;

            var roleLoadout = Profile.GetLoadoutOrDefault(
                    roleLoadoutId,
                    _playerManager.LocalSession,
                    null,
                    _entManager,
                    _prototypeManager,
                    Array.Empty<string>())
                .Clone();

            OpenLoadout(null, roleLoadout, roleLoadoutProto);
            _loadoutWindow!.Title = Loc.GetString(antag.Name);
        };
    }
}
