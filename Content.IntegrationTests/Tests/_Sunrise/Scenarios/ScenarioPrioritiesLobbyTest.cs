#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.Lobby.UI.Roles;
using Content.Client.UserInterface.ControlExtensions;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Preferences.Managers;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Путь приоритетов сценария из редактора персонажа на сервер и одежда куклы в лобби.
/// </summary>
[TestOf(typeof(ScenarioPrioritySelector))]
public sealed class ScenarioPrioritiesLobbyTest : GameTest
{
    private const string Scenario = "SunriseTestLobbyScenario";

    // У людей тон кожи проходит через ползунок и порой теряет точность, тогда редактор сам пометит профиль изменённым.
    private static readonly ProtoId<SpeciesPrototype> Species = "Reptilian";

    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Engineer = "StationEngineer";
    private static readonly ProtoId<JobPrototype> Captain = "Captain";

    // Маска клоуна прячет морду
    private static readonly ProtoId<JobPrototype> Clown = "Clown";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: scenario
  id: {Scenario}
  name: job-name-janitor
  description: job-description-janitor
  votable: false
  jobs: [ {Passenger}, {Engineer} ]
";

    [SidedDependency(Side.Server)] private readonly IServerPreferencesManager _serverPreferences = default!;
    [SidedDependency(Side.Client)] private readonly IClientNetManager _clientNet = default!;
    [SidedDependency(Side.Client)] private readonly IClientPreferencesManager _clientPreferences = default!;
    [SidedDependency(Side.Client)] private readonly ILocalizationManager _clientLoc = default!;
    [SidedDependency(Side.Client)] private readonly IStateManager _clientState = default!;
    [SidedDependency(Side.Client)] private readonly InventorySystem _clientInventory = default!;

    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task ServerCleansForgedProfile()
    {
        var original = _clientPreferences.Preferences!.SelectedCharacter;
        var forged = new HumanoidCharacterProfile().WithScenarioJobPriorities(Scenario, new()
        {
            [Engineer] = JobPriority.High,
            [Captain] = JobPriority.Low,
        });

        // Методы профиля null вместо набора не пропустят, а изменённый клиент может его прислать.
        var sets = (Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>>)
            forged.SunriseProfile.ScenarioJobPriorities;
        sets[ScenarioPrototype.OrdinaryStation] = null!;

        await Client.WaitPost(() =>
            _clientNet.ClientSendMessage(new MsgUpdateCharacter { Profile = forged, Slot = 0 }));
        await RunTicksSync(5);

        Assert.That(
            GetServerProfile().SunriseProfile.ScenarioJobPriorities,
            Is.EqualTo(new Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>>
            {
                [Scenario] = new() { [Engineer] = JobPriority.High },
            }));

        await SaveOnClient(original);
    }

    [Test]
    public async Task EditorTabChangesOnlyItsScenario()
    {
        var original = _clientPreferences.Preferences!.SelectedCharacter;
        var scenarioJobs = new[] { GetName(Passenger), GetName(Engineer) };

        await Server.WaitPost(() => Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, true));
        await Client.WaitPost(() =>
            _clientPreferences.UpdateCharacter(HumanoidCharacterProfile.DefaultWithSpecies(Species), 0));
        await RunTicksSync(5);

        var lobby = (LobbyState) _clientState.CurrentState;
        await Client.WaitPost(() =>
        {
            // Персонаж из базы случайный. Редактор примерит новый профиль на его куклу,
            // а у части видов для этого нет спрайтов.
            foreach (var preview in lobby.Lobby!.GetControlOfType<ProfilePreviewSpriteView>())
            {
                preview.ClearPreview();
            }

            lobby.SwitchState(SunriseLobbyGui.LobbyGuiState.CharacterSetup);
        });
        var editor = lobby.Lobby!.GetControlOfType<HumanoidProfileEditor>().Single();
        var tabs = editor.GetControlOfType<ScenarioPrioritySelector>().Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.IsDirty, Is.False);
            Assert.That(tabs.Visible, Is.True);
            Assert.That(GetJobNames(editor), Does.Contain(GetName(Captain)));
        }

        await Press(FindButton(tabs, "job-name-janitor"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.IsDirty, Is.False);
            Assert.That(GetJobNames(editor), Is.EquivalentTo(scenarioJobs));
        }

        var ordinary = editor.Profile!.JobPriorities;
        var edited = new Dictionary<ProtoId<JobPrototype>, JobPriority>
        {
            [Passenger] = JobPriority.Medium,
            [Engineer] = JobPriority.High,
        };
        await Press(FindButton(FindJob(editor, Engineer), "humanoid-profile-editor-job-priority-high-button"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.IsDirty, Is.True);
            Assert.That(editor.Profile!.GetScenarioJobPriorities(Scenario), Is.EqualTo(edited));
            Assert.That(editor.Profile!.JobPriorities, Is.EqualTo(ordinary));
        }

        await Press(editor.FindControl<Button>("SaveButton"));
        await RunTicksSync(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.IsDirty, Is.False);
            Assert.That(GetJobNames(editor), Is.EquivalentTo(scenarioJobs), "Saving closed the scenario tab.");
            Assert.That(GetServerProfile().GetScenarioJobPriorities(Scenario), Is.EqualTo(edited));
        }

        await Press(tabs.FindControl<Button>("ResetButton"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.IsDirty, Is.True);
            Assert.That(editor.Profile!.HasScenarioJobPriorities(Scenario), Is.False);
            Assert.That(FindJob(editor, Passenger).Selected, Is.EqualTo((int) JobPriority.High));
        }

        await Server.WaitPost(() => Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, false));
        await RunTicksSync(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tabs.Visible, Is.False);
            Assert.That(GetJobNames(editor), Does.Contain(GetName(Captain)));
        }

        await SaveOnClient(original);
        await Client.WaitPost(() => lobby.SwitchState(SunriseLobbyGui.LobbyGuiState.Default));
    }

    [Test]
    public async Task DollWearsGearOfRoundScenario()
    {
        var original = _clientPreferences.Preferences!.SelectedCharacter;
        await SaveOnClient(new HumanoidCharacterProfile()
            .WithJobPriority(Clown, JobPriority.High)
            .WithScenarioJobPriorities(Scenario, new() { [Engineer] = JobPriority.High }));

        await OverrideCVar(Side.Server, SunriseCCVars.ScenarioCurrent, Scenario);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetDollHeadset(), Is.EqualTo(GetHeadset(Engineer)));
            Assert.That(IsDollSnoutHidden(), Is.False);
        }

        await OverrideCVar(Side.Server, SunriseCCVars.ScenarioCurrent, ScenarioPrototype.OrdinaryStation.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetDollHeadset(), Is.EqualTo(GetHeadset(Clown)));
            Assert.That(IsDollSnoutHidden(), Is.True, "The mask was put on without hiding the snout.");
        }

        await SaveOnClient(original);
    }

    private async Task SaveOnClient(HumanoidCharacterProfile profile)
    {
        await Client.WaitPost(() => _clientPreferences.UpdateCharacter(profile, 0));
        await RunTicksSync(5);
    }

    private HumanoidCharacterProfile GetServerProfile()
    {
        return _serverPreferences.GetPreferences(ServerSession!.UserId).SelectedCharacter;
    }

    private EntityUid GetDoll()
    {
        var lobby = (LobbyState) _clientState.CurrentState;
        var panel = lobby.Lobby!.GetControlOfType<LobbyCharacterPreviewPanel>().Single();
        return panel.ProfilePreviewSpriteView.PreviewDummy;
    }

    private EntProtoId? GetDollHeadset()
    {
        return _clientInventory.TryGetSlotEntity(GetDoll(), "ears", out var headset)
            ? CEntMan.GetComponent<MetaDataComponent>(headset.Value).EntityPrototype?.ID
            : null;
    }

    private bool IsDollSnoutHidden()
    {
        var layers = CEntMan.GetComponent<HideableHumanoidLayersComponent>(GetDoll());
        return layers.HiddenLayers.ContainsKey(HumanoidVisualLayers.Snout);
    }

    private EntProtoId GetHeadset(ProtoId<JobPrototype> job)
    {
        return CProtoMan.Index(CProtoMan.Index(job).StartingGear!.Value).Equipment["ears"];
    }

    private string GetName(ProtoId<JobPrototype> job)
    {
        return _clientLoc.GetString(CProtoMan.Index(job).Name);
    }

    private RequirementsSelector FindJob(HumanoidProfileEditor editor, ProtoId<JobPrototype> job)
    {
        return GetJobs(editor).Single(selector => GetTitle(selector) == GetName(job));
    }

    private Button FindButton(Control root, string text)
    {
        return root.GetControlOfType<Button>().Single(button => button.Text == _clientLoc.GetString(text));
    }

    private static List<string?> GetJobNames(HumanoidProfileEditor editor)
    {
        return GetJobs(editor).Select(GetTitle).ToList();
    }

    private static List<RequirementsSelector> GetJobs(HumanoidProfileEditor editor)
    {
        return editor.FindControl<Control>("JobList").GetControlOfType<RequirementsSelector>();
    }

    private static string? GetTitle(RequirementsSelector selector)
    {
        return selector.FindControl<Label>("TitleLabel").Text;
    }

    private async Task Press(Control button)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var position = new ScreenCoordinates(button.GlobalPixelPosition, button.Window?.Id ?? default);
            await Client.DoGuiEvent(
                button,
                new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, position, false, default, default));
        }
    }
}
