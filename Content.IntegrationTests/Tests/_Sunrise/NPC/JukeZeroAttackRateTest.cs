using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.NPC.Components;
using Content.Server.NPC.Events;
using Content.Server.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.NPC;

/// <summary>
/// NPC с оружием, которое не может бить, не должен останавливать расчёт движения остальных NPC.
/// </summary>
[TestOf(typeof(NPCJukeSystem))]
public sealed class JukeZeroAttackRateTest : GameTest
{
    private const string Npc = "SunriseJukeTestNpc";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Npc}
  components:
  - type: MeleeWeapon
    attackRate: 0
    damage:
      types:
        Blunt: 1
  - type: NPCJuke
    jukeType: Away
  - type: NPCMeleeCombat
  - type: NPCSteering
";

    [Test]
    public async Task ZeroAttackRateDoesNotThrow()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var npc = SEntMan.SpawnEntity(Npc, map.GridCoords);
            var target = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(1f, 0f)));
            SEntMan.GetComponent<NPCMeleeCombatComponent>(npc).Target = target;

            var ev = new NPCSteeringEvent(
                SEntMan.GetComponent<NPCSteeringComponent>(npc),
                SEntMan.GetComponent<TransformComponent>(npc),
                Vector2.Zero,
                Angle.Zero);

            Assert.DoesNotThrow(() => SEntMan.EventBus.RaiseLocalEvent(npc, ref ev));

            // Иначе NPC продолжит рулить вне теста.
            SEntMan.DeleteEntity(npc);
        });
    }
}
