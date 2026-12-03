using Content.IntegrationTests.Tests.Movement;
using Content.Shared._Starlight.Structures.Flip;
using Content.Shared._Sunrise.Movement.Pulling;
using Content.Shared.Input;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Structures;

public sealed class TablePullInteractionTests : MovementTest
{
    [Test]
    public async Task PullKeyShowsGrabAndMovementFlipsTable()
    {
        var target = await SpawnTarget("Table");
        var serverTable = ToServer(target);
        await Server.WaitPost(() => SEntMan.GetComponent<FlippableStructureComponent>(serverTable).PullImmediateChance = 0f);
        await PressKey(ContentKeyFunctions.TryPullObject);
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(serverTable), Is.False);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.True);
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(serverTable), Is.True);
        });
        await Client.WaitAssertion(() =>
        {
            var clientTable = CEntMan.GetEntity(target);
            Assert.That(CEntMan.EntityExists(clientTable), Is.True);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientTable).Visible, Is.True);
            Assert.That(CEntMan.HasComponent<ActivePullingAnimationComponent>(clientTable), Is.True);
        });

        await Move(DirectionFlag.West, 0.25f);
        await RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(serverTable), Is.True);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
            var found = false;
            var query = SEntMan.EntityQueryEnumerator<FlippedStructureComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out _, out var meta))
                found |= meta.EntityPrototype?.ID == "TableFlipped";
            Assert.That(found, Is.True);
        });
    }
}
