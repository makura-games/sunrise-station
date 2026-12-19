#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Silicons.Borgs.Components;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Silicons.Borgs;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Console;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.Minds;

[TestFixture]
public sealed class MmiGhostRoleTests : GameTest
{
    private const string TestMobProtoId = "MmiResetTestMob";
    private const string BrainProtoId = "OrganHumanBrain";
    private const string MmiProtoId = "MMI";

    [TestPrototypes]
    private const string Prototypes = $"""
        - type: entity
          id: {TestMobProtoId}
          components:
          - type: MobState
        """;

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true
    };

    /// <summary>
    /// Пустой мозг в ММИ получает гостевую роль системы ММИ, призрак занимает её, разум
    /// переносится на ММИ, а сброс роли извлекает мозг и оставляет игрока призраком.
    /// </summary>
    [Test]
    public async Task EmptyBrainGhostRoleTakeoverAndReset()
    {
        var pair = Pair;
        var server = pair.Server;
        var client = pair.Client;
        var mapData = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var sPlayerMan = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
        var cPlayerMan = client.ResolveDependency<ISharedPlayerManager>();
        var conHost = client.ResolveDependency<IConsoleHost>();
        var mindSystem = entMan.System<SharedMindSystem>();
        var containerSystem = entMan.System<SharedContainerSystem>();
        var ghostRoleSystem = entMan.System<GhostRoleSystem>();
        var borgSystem = entMan.System<BorgSystem>();
        var roleSystem = entMan.System<SharedRoleSystem>();
        var session = sPlayerMan.Sessions.Single();
        var originalPlayerMindId = session.ContentData()!.Mind!.Value;

        EntityUid originalPlayerMob = default;
        EntityUid mmi = default;
        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            originalPlayerMob = entMan.SpawnEntity(TestMobProtoId, mapData.GridCoords);
            mindSystem.TransferTo(originalPlayerMindId, originalPlayerMob, true);
            mmi = entMan.SpawnEntity(MmiProtoId, mapData.GridCoords);
            brain = entMan.SpawnEntity(BrainProtoId, mapData.GridCoords);
        });
        await PoolManager.WaitUntil(server, () => session.AttachedEntity == originalPlayerMob);
        // Клиенту нужно применить серверное состояние, чтобы его сессия видела прикреплённую сущность.
        await PoolManager.WaitUntil(client, () => cPlayerMan.LocalEntity != null);

        // Вставляем пустой мозг в ММИ.
        var hasSlot = false;
        var inserted = false;
        await server.WaitPost(() =>
        {
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            hasSlot = containerSystem.TryGetContainer(mmi, mmiComp.BrainSlotId, out var slot);
            inserted = hasSlot && containerSystem.Insert(brain, slot!);
        });
        await PoolManager.WaitUntil(server, () => entMan.HasComponent<GhostRoleComponent>(brain));

        uint brainGhostRoleIdentifier = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(hasSlot, Is.True);
            Assert.That(inserted, Is.True);
            brainGhostRoleIdentifier = entMan.GetComponent<GhostRoleComponent>(brain).Identifier;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(brain), Is.True);
                Assert.That(entMan.HasComponent<MmiGhostRoleComponent>(brain), Is.True);
                Assert.That(ghostRoleSystem.GhostRoles.Any(r => r.Owner == brain), Is.True);
            });
        });

        // Игрок становится призраком и занимает гостевую роль мозга.
        conHost.ExecuteCommand("ghost");
        await PoolManager.WaitUntil(server, () =>
            session.AttachedEntity is { } attached && entMan.HasComponent<GhostComponent>(attached));

        await server.WaitPost(() => ghostRoleSystem.Takeover(session, brainGhostRoleIdentifier));
        await PoolManager.WaitUntil(server, () => session.AttachedEntity == mmi);

        EntityUid mindId = default;
        MindComponent? mind = null;
        await server.WaitAssertion(() =>
        {
            mindId = session.ContentData()!.Mind!.Value;
            mind = entMan.GetComponent<MindComponent>(mindId);
            Assert.Multiple(() =>
            {
                // Разум перенесён с мозга на ММИ и получил роль киборгового мозга.
                Assert.That(session.AttachedEntity, Is.EqualTo(mmi));
                Assert.That(mind.OwnedEntity, Is.EqualTo(mmi));
                Assert.That(roleSystem.MindHasRole<SiliconBrainRoleComponent>(mindId), Is.True);

                // Гостевая роль системы ММИ снята с мозга при занятии.
                Assert.That(entMan.HasComponent<GhostRoleComponent>(brain), Is.False);
                Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(brain), Is.False);
                Assert.That(entMan.HasComponent<MmiGhostRoleComponent>(brain), Is.False);
                Assert.That(ghostRoleSystem.GhostRoles.Any(r => r.Owner == brain), Is.False);
            });
        });

        // Сбрасываем роль: действующего лица без рук достаточно, мозг не должен потеряться.
        var resetResult = false;
        await server.WaitPost(() =>
        {
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            resetResult = borgSystem.TryResetMmiRole((mmi, mmiComp), originalPlayerMob);
        });
        await PoolManager.WaitUntil(server, () =>
            session.AttachedEntity is { } attached && entMan.HasComponent<GhostComponent>(attached));

        await server.WaitAssertion(() =>
        {
            var mmiAfter = entMan.GetComponent<MMIComponent>(mmi);
            Assert.Multiple(() =>
            {
                Assert.That(resetResult, Is.True);
                Assert.That(entMan.Deleted(brain), Is.False);
                Assert.That(mmiAfter.BrainSlot.Item, Is.Null);
                Assert.That(entMan.HasComponent<GhostRoleComponent>(brain), Is.False);
                Assert.That(entMan.HasComponent<GhostRoleComponent>(mmi), Is.False);
                Assert.That(session.AttachedEntity, Is.Not.EqualTo(mmi));
                Assert.That(session.AttachedEntity, Is.Not.Null);
                Assert.That(entMan.HasComponent<GhostComponent>(session.AttachedEntity!.Value), Is.True);
                Assert.That(mind!.OwnedEntity, Is.EqualTo(session.AttachedEntity));
            });
        });
    }

    /// <summary>
    /// Занятый мозг при вставке в ММИ не получает гостевую роль, а заранее существующая
    /// чужая гостевая роль сохраняется после извлечения мозга.
    /// </summary>
    [Test]
    public async Task OccupiedBrainAndForeignGhostRolePreserved()
    {
        var pair = Pair;
        var server = pair.Server;
        var mapData = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var sPlayerMan = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
        var mindSystem = entMan.System<SharedMindSystem>();
        var containerSystem = entMan.System<SharedContainerSystem>();
        var roleSystem = entMan.System<SharedRoleSystem>();
        var session = sPlayerMan.Sessions.Single();
        var playerMindId = session.ContentData()!.Mind!.Value;

        EntityUid mmi = default;
        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            mmi = entMan.SpawnEntity(MmiProtoId, mapData.GridCoords);
            brain = entMan.SpawnEntity(BrainProtoId, mapData.GridCoords);

            // Заранее существующая чужая гостевая роль без маркера ММИ.
            entMan.EnsureComponent<GhostRoleComponent>(brain);
            entMan.EnsureComponent<GhostTakeoverAvailableComponent>(brain);
        });
        await PoolManager.WaitUntil(server, () => entMan.HasComponent<GhostRoleComponent>(brain));

        // Пустой мозг с чужой ролью: система ММИ свою роль поверх не создаёт.
        var hasSlot = false;
        var inserted = false;
        await server.WaitPost(() =>
        {
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            hasSlot = containerSystem.TryGetContainer(mmi, mmiComp.BrainSlotId, out var slot);
            inserted = hasSlot && containerSystem.Insert(brain, slot!);
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<MMIComponent>(mmi).BrainSlot.Item == brain);

        await server.WaitAssertion(() =>
        {
            Assert.That(hasSlot, Is.True);
            Assert.That(inserted, Is.True);
            Assert.That(entMan.HasComponent<MmiGhostRoleComponent>(brain), Is.False);
        });

        // Извлекаем мозг: чужая гостевая роль должна сохраниться.
        var removed = false;
        await server.WaitPost(() =>
        {
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            hasSlot = containerSystem.TryGetContainer(mmi, mmiComp.BrainSlotId, out var slot);
            removed = hasSlot && containerSystem.Remove(brain, slot!);
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<MMIComponent>(mmi).BrainSlot.Item == null);

        await server.WaitAssertion(() =>
        {
            Assert.That(hasSlot, Is.True);
            Assert.That(removed, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<GhostRoleComponent>(brain), Is.True);
                Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(brain), Is.True);
                Assert.That(entMan.HasComponent<MmiGhostRoleComponent>(brain), Is.False);
            });
        });

        // Теперь мозг занят разумом игрока: вставка переносит разум на ММИ без гостевой роли ММИ.
        await server.WaitPost(() =>
        {
            mindSystem.TransferTo(playerMindId, brain, true);
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            hasSlot = containerSystem.TryGetContainer(mmi, mmiComp.BrainSlotId, out var slot);
            inserted = hasSlot && containerSystem.Insert(brain, slot!);
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<MindComponent>(playerMindId).OwnedEntity == mmi);

        MindComponent? mind = null;
        await server.WaitAssertion(() =>
        {
            Assert.That(hasSlot, Is.True);
            Assert.That(inserted, Is.True);
            mind = entMan.GetComponent<MindComponent>(playerMindId);
            Assert.Multiple(() =>
            {
                Assert.That(mind.OwnedEntity, Is.EqualTo(mmi));
                Assert.That(roleSystem.MindHasRole<SiliconBrainRoleComponent>(playerMindId), Is.True);
                Assert.That(entMan.HasComponent<MmiGhostRoleComponent>(brain), Is.False);
            });
        });

        // Извлечение снова возвращает разум на мозг и не трогает чужую гостевую роль.
        await server.WaitPost(() =>
        {
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            hasSlot = containerSystem.TryGetContainer(mmi, mmiComp.BrainSlotId, out var slot);
            removed = hasSlot && containerSystem.Remove(brain, slot!);
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<MindComponent>(playerMindId).OwnedEntity == brain);

        await server.WaitAssertion(() =>
        {
            Assert.That(hasSlot, Is.True);
            Assert.That(removed, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(mind!.OwnedEntity, Is.EqualTo(brain));
                Assert.That(roleSystem.MindHasRole<SiliconBrainRoleComponent>(playerMindId), Is.False);
                Assert.That(entMan.HasComponent<GhostRoleComponent>(brain), Is.True);
                Assert.That(entMan.HasComponent<MmiGhostRoleComponent>(brain), Is.False);
            });
        });
    }
}
