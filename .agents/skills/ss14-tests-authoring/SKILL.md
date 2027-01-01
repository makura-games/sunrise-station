---
name: ss14-tests-authoring
description: Deciding whether a test is worth adding in Space Station 14 and writing it — which tests are useless, GameTest and InteractionTest samples, choice of environment, tick synchronization, stable assertions. Use before adding, changing, or reviewing any unit or integration test.
---

# Writing your own tests in SS14

`PoolManager` and `TestPair` internals are in `ss14-tests-poolmanager`. This skill decides whether the test should exist and how to write it.

## Do not add a test by default

Every integration test makes CI slower for everybody and has to be repaired after each refactoring or balance change. In #4589 the fork deleted 19 files of its own generated tests: they had the form of a test without its point, and only slowed down CI.

Add a test only when one of these is true:

1. The user asked for it.
2. A bug is fixed that would come back unnoticed. The test must fail without the fix.
3. The rule is expensive to check by hand, and a mistake in it costs a lot: saves and the database, money and limits, several systems reacting to one event, client and server agreeing on a state, reconnecting, round start and end.

In all other cases write in the answer or in the PR how to check the change by hand: what to spawn, what to do, what must happen.

### Three questions before writing

1. Which plausible bug will make this test fail? Name the line that somebody could break. "If the feature is deleted" does not count.
2. Will the test stay green after a refactoring or a balance change that keeps the behavior?
3. Does anything else already find it: the compiler, the YAML linter, `check_locale.py`, `check_startup.cs`, the tests that spawn every prototype?

If the first answer is vague, the second is "no", or the third is "yes", do not write the test.

### Useless tests

| Test | Why it is useless | Do instead |
| --- | --- | --- |
| `Limit` equals `12`, a crate contains 24 bags, a prototype has these parents | Copies the data. Fails on every balance change and never finds a bug | Nothing. To protect a relation, check the relation, for example that every listed item can be bought |
| `HasIndex("MyItem")`, `HasString("my-key")` | The YAML linter and `check_locale.py` do it. CI reports it as `ss14-test-checks-data` | Nothing |
| Spawns an entity and checks that it exists or has a component from its own YAML | Checks the engine | Check what happens after the player acts |
| Repeats the formula of the method, or a method made `public static` only for the test | Both copies contain the same mistake | Check the result in the game world |
| Sets `comp.Active = true`, then checks that `Active` is `true` | The code under test never runs | Raise the event or perform the interaction that must set it |
| Reads private fields or calls private methods through reflection | Breaks on refactoring, skips the real path | Use the public API or the player's action |
| The name promises one thing, the assertions check another | Gives false confidence | Assert exactly what the name says |
| Several tests that fail together from the same change | One signal, several times the cost | One test, or `[TestCase]` when the inputs lead to different branches |

One feature rarely needs more than two or three tests.

## Writing the test

1. State the behavior in one sentence and use it as the name: `ZeroAttackRateDoesNotThrow`, `DeathTriggerWithoutActivationFailsSurviveObjective`.
2. Choose the base class:
   - a player interacts with something: `InteractionTest`;
   - anything else that needs entities, systems, or prototypes: `GameTest`;
   - pure calculation without IoC and ticks: a plain NUnit test in `Content.Tests`.
3. Put the smallest prototype that reproduces the situation in `[TestPrototypes]`. Use a real prototype only when its own settings are what you check.
4. Act through the same entry point as the game: an interaction, an event, a public method of the system.
5. Assert the result that a player or another system would notice.
6. Run it with the fix disabled and make sure it fails for the expected reason, then with the fix. A test that has never been red proves nothing.

Fork tests live in `Content.IntegrationTests/Tests/_Sunrise/<Feature>`, the class is `sealed`.

### Sample 1: a fixed bug

`1 / attackRate` threw an exception for an NPC whose weapon cannot attack, and all other NPCs stopped moving.

```csharp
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
            var npc = SSpawnAtPosition(Npc, map.GridCoords);
            var target = SSpawnAtPosition(null, map.GridCoords.Offset(new Vector2(1f, 0f)));
            SComp<NPCMeleeCombatComponent>(npc).Target = target;

            var ev = new NPCSteeringEvent(SComp<NPCSteeringComponent>(npc), SComp<TransformComponent>(npc), Vector2.Zero, Angle.Zero);
            Assert.DoesNotThrow(() => SEntMan.EventBus.RaiseLocalEvent(npc, ref ev));
        });
    }
}
```

Why it is useful: it breaks if somebody removes the check for zero, and it does not depend on any number in the game.

### Sample 2: a player action

```csharp
public sealed class WeldableTests : InteractionTest
{
    public const string Locker = "LockerFreezer";

    [Test]
    public async Task WeldLocker()
    {
        await SpawnTarget(Locker);
        var comp = Comp<WeldableComponent>();
        Assert.That(comp.IsWelded, Is.False);

        await InteractUsing(Weld);
        Assert.That(comp.IsWelded, Is.True);
    }
}
```

`InteractionTest` spawns the player, sends real input, waits for `DoAfter` and synchronizes both sides. Alt-click is `Interact(altInteract: true)`, windows are `SendBui(...)` and `IsUiOpen(...)`.

### Sample 3: two outcomes that are easy to confuse

`RedspaceImplantSurviveTest` has one scenario method and two tests: the owner activated the implant and survived, or died and the same implant removed the body. In both cases the body is deleted, but the objective must be completed only in the first one. A pair of tests is justified when similar inputs must give different results.

## Environment

- `GameTest` takes the pair from the pool, injects `SEntMan`, `SProtoMan`, `CEntMan` and returns the pair. Do not call `PoolManager.GetServerClient()` in new tests.
- Override `PoolSettings` only for a reason: `DummyTicker = false` for a real round, `InLobby = true` for the lobby, `Dirty = true` when the test changes state that the pool cannot restore.
- Create entities with `SSpawn`, `SSpawnAtPosition` or `Spawn`: `GameTest` deletes them after the test and does not track entities from `SEntMan.SpawnEntity`.
- Change the game in `WaitPost(...)`, check it in `WaitAssertion(...)`. A scenario without ticks may act and check in one `WaitAssertion(...)`.
- Before checking the other side, run the ticks that it needs: `await Pair.RunTicksSync(5)`, for UI about 15 (client → server → client). Explain any other number in a comment.
- For durations use `SGameTiming.TickPeriod`, and check the state both before and after the moment.

## Checklist

- The bug that the test finds is named in the `<summary>` or in the PR.
- The test failed without the change.
- Nothing from the table of useless tests.
- It passes three times in a row and does not depend on other tests.
- No extra pool settings, magic waits, or random values.
