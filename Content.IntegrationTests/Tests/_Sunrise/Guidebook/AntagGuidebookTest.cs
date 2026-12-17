#nullable enable
using System.Collections.Generic;
using Content.Client._Sunrise.Guidebook;
using Content.Client.Gameplay;
using Content.Client.Guidebook;
using Content.Shared.Guidebook;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Client.State;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Guidebook;

[TestFixture]
public sealed class AntagGuidebookTest
{
    private const string EnabledRole = "SunriseTestGuidebookMindRole";
    private const string DisabledRole = "SunriseTestGuidebookDisabledMindRole";
    private static readonly ProtoId<GuideEntryPrototype> Guide = "Construction";

    [TestPrototypes]
    private const string Prototypes = """
        - type: playTimeTracker
          id: SunriseTestGuidebookTracker

        - type: playTimeTracker
          id: SunriseTestGuidebookDisabledTracker

        - type: antag
          id: SunriseTestGuidebookAntag
          name: roles-antag-traitor-name
          objective: roles-antag-traitor-objective
          playTimeTracker: SunriseTestGuidebookTracker
          guides: [Construction]
          openGuidebookOnRoleAcquisition: true

        - type: antag
          id: SunriseTestGuidebookDisabledAntag
          name: roles-antag-traitor-name
          objective: roles-antag-traitor-objective
          playTimeTracker: SunriseTestGuidebookDisabledTracker
          guides: [Construction]
          openGuidebookOnRoleAcquisition: false

        - type: entity
          id: SunriseTestGuidebookMindRole
          parent: BaseMindRoleAntag
          components:
          - type: MindRole
            antagPrototype: SunriseTestGuidebookAntag

        - type: entity
          id: SunriseTestGuidebookDisabledMindRole
          parent: BaseMindRoleAntag
          components:
          - type: MindRole
            antagPrototype: SunriseTestGuidebookDisabledAntag
        """;

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public async Task OpensConfiguredGuideOnRoleAcquisitionAndTransfer(bool enabled, bool roleBeforeControl)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var minds = server.System<SharedMindSystem>();
        var roles = server.System<SharedRoleSystem>();
        EntProtoId role = enabled ? EnabledRole : DisabledRole;
        EntityUid mind = default, firstBody = default;
        var opened = new List<ProtoId<GuideEntryPrototype>?>();

        void OnOpen(List<ProtoId<GuideEntryPrototype>> guides, List<ProtoId<GuideEntryPrototype>>? roots,
            ProtoId<GuideEntryPrototype>? root, bool children, ProtoId<GuideEntryPrototype>? selected)
        {
            opened.Add(selected);
        }

        await client.WaitPost(() =>
        {
            client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>();
            client.System<GuidebookSystem>().OnGuidebookOpen += OnOpen;
        });

        try
        {
            await server.WaitPost(() =>
            {
                firstBody = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
                mind = minds.CreateMind(null, "Guidebook test").Owner;
                minds.TransferTo(mind, firstBody);
                if (roleBeforeControl)
                    roles.MindAddRole(mind, role);
                minds.SetUserId(mind, pair.Player!.UserId);
            });
            await CheckOpenedCount(pair, opened, enabled && roleBeforeControl ? 1 : 0);

            if (!roleBeforeControl)
                await server.WaitPost(() => roles.MindAddRole(mind, role));
            await CheckOpenedCount(pair, opened, enabled ? 1 : 0);
            // Повторный кадр после синхронизации не должен открывать гайд повторно.
            await CheckOpenedCount(pair, opened, enabled ? 1 : 0);

            await server.WaitPost(() => roles.MindRemoveRole((mind, null), new EntProtoId<MindRoleComponent>(role.Id)));
            await CheckOpenedCount(pair, opened, enabled ? 1 : 0);
            await server.WaitPost(() => roles.MindAddRole(mind, role));
            await CheckOpenedCount(pair, opened, enabled ? 2 : 0);

            await server.WaitPost(() =>
            {
                var body = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
                minds.TransferTo(mind, body);
            });
            await CheckOpenedCount(pair, opened, enabled ? 3 : 0);
            await CheckOpenedCount(pair, opened, enabled ? 3 : 0);
        }
        finally
        {
            await client.WaitPost(() => client.System<GuidebookSystem>().OnGuidebookOpen -= OnOpen);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VisitAndEntityReattachDoNotReopenConfiguredGuide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var minds = server.System<SharedMindSystem>();
        var roles = server.System<SharedRoleSystem>();
        EntityUid mind = default, firstBody = default;
        var opened = new List<ProtoId<GuideEntryPrototype>?>();

        void OnOpen(List<ProtoId<GuideEntryPrototype>> guides, List<ProtoId<GuideEntryPrototype>>? roots,
            ProtoId<GuideEntryPrototype>? root, bool children, ProtoId<GuideEntryPrototype>? selected)
        {
            opened.Add(selected);
        }

        await client.WaitPost(() =>
        {
            client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>();
            client.System<GuidebookSystem>().OnGuidebookOpen += OnOpen;
        });

        try
        {
            await server.WaitPost(() =>
            {
                firstBody = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
                mind = minds.CreateMind(null, "Guidebook test").Owner;
                minds.TransferTo(mind, firstBody);
                roles.MindAddRole(mind, EnabledRole);
                minds.SetUserId(mind, pair.Player!.UserId);
            });
            await CheckOpenedCount(pair, opened, 1);

            await server.WaitPost(() =>
            {
                var observer = server.EntMan.SpawnEntity("MobObserver", map.GridCoords);
                minds.Visit(mind, observer);
            });
            await CheckOpenedCount(pair, opened, 1);

            await server.WaitPost(() => minds.UnVisit(mind));
            await CheckOpenedCount(pair, opened, 1);

            // Между отсоединением и повторной привязкой тела возможен отдельный кадр.
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
            await CheckOpenedCount(pair, opened, 1);
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, firstBody));
            await CheckOpenedCount(pair, opened, 1);
        }
        finally
        {
            await client.WaitPost(() => client.System<GuidebookSystem>().OnGuidebookOpen -= OnOpen);
        }

        await pair.CleanReturnAsync();
    }

    private static async Task CheckOpenedCount(
        Content.IntegrationTests.Pair.TestPair pair,
        List<ProtoId<GuideEntryPrototype>?> opened,
        int expected)
    {
        await pair.RunTicksSync(5);
        await pair.SyncTicks(targetDelta: 1);
        // Интеграционный цикл не исполняет кадры отрисовки самостоятельно.
        await pair.Client.WaitPost(() => pair.Client.System<AntagGuidebookSystem>().FrameUpdate(0f));
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(opened, Has.Count.EqualTo(expected));
            Assert.That(opened, Is.All.EqualTo(Guide));
        });
    }
}
