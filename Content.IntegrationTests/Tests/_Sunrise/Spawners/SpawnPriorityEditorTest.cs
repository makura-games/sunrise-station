using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Spawners;

public sealed class SpawnPriorityEditorTest : GameTest
{
    [Test]
    public async Task ServerSettingOnlyChangesRowVisibility()
    {
        HumanoidProfileEditor editor = null!;
        BoxContainer row = null!;
        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, false);
        try
        {
            await Client.WaitAssertion(() =>
            {
                editor = new HumanoidProfileEditor(
                    Client.ResolveDependency<IClientPreferencesManager>(),
                    Client.ResolveDependency<IConfigurationManager>(),
                    CEntMan,
                    Client.ResolveDependency<IFileDialogManager>(),
                    Client.ResolveDependency<ILogManager>(),
                    Client.ResolveDependency<IPlayerManager>(),
                    Client.ResolveDependency<IPrototypeManager>(),
                    Client.ResolveDependency<IResourceManager>(),
                    Client.ResolveDependency<JobRequirementsManager>(),
                    Client.ResolveDependency<MarkingManager>());
                Client.ResolveDependency<IUserInterfaceManager>().StateRoot.AddChild(editor);
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies()
                    .WithSpawnPriorityPreference(SpawnPriorityPreference.Cryosleep), 0);
                row = editor.FindControl<BoxContainer>("SpawnPriorityRow");
                Assert.That(row.Visible, Is.True);
            });

            await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, true);
            await Client.WaitAssertion(() =>
            {
                Assert.That(row.Visible, Is.False);
                Assert.That(editor.Profile.SpawnPriority, Is.EqualTo(SpawnPriorityPreference.Cryosleep));
            });

            await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, false);
            await Client.WaitAssertion(() =>
            {
                Assert.That(row.Visible, Is.True);
                var button = editor.FindControl<OptionButton>("SpawnPriorityButton");
                Assert.That(button.SelectedId, Is.EqualTo((int) SpawnPriorityPreference.Cryosleep));
            });
        }
        finally
        {
            await Client.WaitPost(() => editor?.Orphan());
        }
    }
}
