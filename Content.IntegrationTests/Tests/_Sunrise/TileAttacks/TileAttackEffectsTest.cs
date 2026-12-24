#nullable enable
using Content.Client._Sunrise.TileAttacks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.TileAttacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Sunrise.TileAttacks;

/// <summary>
/// Эффекты маленьких атак приходят с сервера, а больших появляются только у клиентов.
/// </summary>
[TestOf(typeof(TileAttackEffectsSystem))]
public sealed class TileAttackEffectsTest : ArenaFixture
{
    private const string Effect = "SunriseEffectsTestEffect";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: SunriseEffectsTestEffect
  components:
  - type: TimedDespawn
    lifetime: 10

- type: tileAttack
  id: SunriseEffectsTestSmall
  shape: !type:TileAttackSquare
    radius: 1
  tileEffect: SunriseEffectsTestEffect

- type: tileAttack
  id: SunriseEffectsTestLarge
  shape: !type:TileAttackSquare
    radius: 3
  tileEffect: SunriseEffectsTestEffect
";

    [SidedDependency(Side.Server)] private readonly TileAttackSystem _tileAttack = default!;

    public override PoolSettings PoolSettings => new() { Connected = true };

    [TestCase("SunriseEffectsTestSmall", 9, 0)]
    [TestCase("SunriseEffectsTestLarge", 0, 49)]
    public async Task ClientsDrawLargeAttacksThemselves(string attack, int fromServer, int fromClient)
    {
        await Server.WaitAssertion(() => SpawnPlayer(ServerSession!, At(0, 5)));
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, attack), Is.True);
        });

        await RunTicksSync(10);

        await Server.WaitAssertion(() => Assert.That(CountEffects(SEntMan, false), Is.EqualTo(fromServer), "Server"));
        await Client.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(CountEffects(CEntMan, false), Is.EqualTo(fromServer), "Seen by the client");
                Assert.That(CountEffects(CEntMan, true), Is.EqualTo(fromClient), "Spawned by the client");
            }
        });
    }

    private static int CountEffects(IEntityManager entMan, bool clientSide)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<TimedDespawnComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == Effect && entMan.IsClientSide(uid) == clientSide)
                count++;
        }

        return count;
    }
}
