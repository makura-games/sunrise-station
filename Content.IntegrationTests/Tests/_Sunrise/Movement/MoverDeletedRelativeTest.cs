using Content.IntegrationTests.Fixtures;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Movement;

/// <summary>
/// Персонаж, который помнит уже удалённый грид, не должен засорять лог ошибками при отправке состояния.
/// </summary>
[TestOf(typeof(SharedMoverController))]
public sealed class MoverDeletedRelativeTest : GameTest
{
    [Test]
    public async Task DeletedRelativeDoesNotLogErrors()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnEntity(null, map.MapCoords);
            var mover = SEntMan.AddComponent<InputMoverComponent>(uid);
            var relative = SEntMan.SpawnEntity(null, map.MapCoords);
            mover.RelativeEntity = relative;

            Assert.That(GetState(mover).RelativeEntity, Is.EqualTo(SEntMan.GetNetEntity(relative)));

            SEntMan.DeleteEntity(relative);
            // Ошибка в логе сама провалит тест.
            Assert.That(GetState(mover).RelativeEntity, Is.EqualTo(NetEntity.Invalid));
        });
    }

    private InputMoverComponentState GetState(InputMoverComponent mover)
    {
        return (InputMoverComponentState) SEntMan.GetComponentState(SEntMan.EventBus, mover, null, GameTick.Zero)!;
    }
}
