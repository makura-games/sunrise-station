#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.OreVents;
using Content.Server.Pinpointer;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Pinpointer;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.OreVents;

/// <summary>
/// Куда ведёт пинпоинтер жил, пока шахтёр обследует их одну за другой.
/// </summary>
[TestOf(typeof(OreVentPinpointerSystem))]
public sealed class OreVentPinpointerTest : SurfaceFixture
{
    private const string Pinpointer = "SunriseVentPinpointer";
    private const string Scanner = "MineralScannerUnpowered";
    private const string Vent = "SunriseOreVentPinpointerTestVent";

    // Настоящую жилу обследуют четыре секунды
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: SunriseOreVentSmall
  id: {Vent}
  components:
  - type: OreVent
    workTime: 1
";

    [SidedDependency(Side.Server)] private readonly PinpointerSystem _pinpointer = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;

    [Test]
    public async Task LeadsToTheNearestVentNobodySurveyed()
    {
        var far = await SpawnAtPosition(Vent, At(8, 0));
        var near = await SpawnAtPosition(Vent, At(-4, 0));
        var miner = await SpawnAtPosition(Player, At(0, 0));
        var scanner = await SpawnAtPosition(Scanner, At(0, 0));
        var pinpointer = await SpawnAtPosition(Pinpointer, At(0, 0));

        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(miner, scanner), Is.True);
            _pinpointer.TogglePinpointer(pinpointer);
        });
        Assert.That(await GetTarget(pinpointer), Is.EqualTo(near));

        await Survey(miner, scanner, near);
        Assert.That(await GetTarget(pinpointer), Is.EqualTo(far));

        await Survey(miner, scanner, far);
        Assert.That(await GetTarget(pinpointer), Is.Null);
        Assert.That(SComp<PinpointerComponent>(pinpointer).IsActive, Is.False, "There is nothing left to look for");
    }

    private async Task Survey(EntityUid miner, EntityUid scanner, EntityUid vent)
    {
        await Server.WaitPost(() =>
        {
            var tile = GetTile(vent);
            MoveTo(miner, tile.X + 1, tile.Y);
            _interaction.InteractUsing(miner, scanner, vent, At(tile.X, tile.Y));
        });
        await RunServer(1.3f);
    }

    /// <summary>
    /// Даёт прибору время обновиться и возвращает, куда он ведёт.
    /// </summary>
    private async Task<EntityUid?> GetTarget(EntityUid pinpointer)
    {
        await RunServer(1.1f);
        return SComp<PinpointerComponent>(pinpointer).Target;
    }
}
