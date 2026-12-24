#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.BodyVault;
using Content.Server.Ghost;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.BodyVault;

/// <summary>
/// Кого берут хранилища тел, что происходит внутри и в каком виде тела возвращаются.
/// </summary>
[TestOf(typeof(BodyVaultSystem))]
public sealed class BodyVaultTest : SurfaceFixture
{
    private const string Vault = "SunriseBodyVaultTestVault";
    private const string Swallower = "SunriseBodyVaultTestSwallower";
    private const string Human = "MobHuman";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: {Mob}
  id: {Vault}
  components:
  - type: BodyVault
    capacity: 2

- type: entity
  parent: {Mob}
  id: {Swallower}
  components:
  - type: DoAfter
  - type: BodyVault
  - type: BodySwallower
    delay: 2
";

    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _bloodstream = default!;
    [SidedDependency(Side.Server)] private readonly BodyVaultSystem _vault = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly GhostSystem _ghost = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _container = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _mind = default!;

    [TestCase(MobState.Critical)]
    [TestCase(MobState.Dead)]
    public async Task TimeStopsInside(MobState state)
    {
        var stored = await AddPlayer(1, 0, Human);
        EntityUid outside = default;
        EntityUid vault = default;
        Condition storedBefore = default;
        Condition outsideBefore = default;

        await Server.WaitAssertion(() =>
        {
            outside = SpawnBody(Human, -1, 0, state);
            _bloodstream.TryModifyBleedAmount(outside, 5f);
            outsideBefore = GetCondition(outside);
            WoundTo(stored, state);
            _bloodstream.TryModifyBleedAmount(stored, 5f);
            storedBefore = GetCondition(stored);

            vault = SSpawnAtPosition(Vault, At(0, 0));
            Assert.That(_vault.TryStore(SEntity<BodyVaultComponent>(vault), stored), Is.True);

            // Карта, снятая с паузы, не должна разбудить и тело
            _map.SetPaused(Ground.Owner, true);
            _map.SetPaused(Ground.Owner, false);
        });

        await RunServer(12f);
        await Server.WaitAssertion(() =>
        {
            var outsideAfter = GetCondition(outside);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(outsideAfter.Blood, Is.LessThan(outsideBefore.Blood), "Nobody bleeds here");
                if (state == MobState.Dead)
                    Assert.That(outsideAfter.Rot, Is.GreaterThan(outsideBefore.Rot), "Nobody rots here");
                else
                    Assert.That(outsideAfter.Damage, Is.GreaterThan(outsideBefore.Damage), "Nobody suffocates here");
            }

            var organs = SComp<BodyComponent>(stored).Organs!.ContainedEntities;
            Assert.That(GetPaused(), Is.EquivalentTo(organs.Append(stored)));
            Assert.That(GetCondition(stored), Is.EqualTo(storedBefore));

            Damage(vault, LethalDamage);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetCondition(stored), Is.EqualTo(storedBefore), "The body came out different");
                Assert.That(GetTile(stored), Is.EqualTo(Vector2i.Zero));
                AssertReleased(stored);
            }
        });
    }

    [TestCase(false, Description = "Само по себе")]
    [TestCase(true, Description = "Вместе со шкафом, в котором лежало")]
    [RunOnSide(Side.Server)]
    public void DeletedVaultLeavesTheBody(bool locked)
    {
        var vault = SpawnVault();
        var body = SpawnBody(Human, 1, 0, MobState.Dead);
        Assert.That(_vault.TryStore(vault, body), Is.True);

        SDeleteNow(locked ? Lock(vault) : vault.Owner);

        Assert.That(SEntMan.Deleted(vault), Is.True);
        Assert.That(SEntMan.Deleted(body), Is.False);
        AssertReleased(body);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void RevivedBodyComesOut()
    {
        var vault = SpawnVault();
        var body = SpawnBody(Human, 1, 0, MobState.Critical);
        Assert.That(_vault.TryStore(vault, body), Is.True);

        Damage(body, -_damageable.GetTotalDamage(body).Float());

        Assert.That(SComp<MobStateComponent>(body).CurrentState, Is.EqualTo(MobState.Alive));
        AssertReleased(body);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void VaultTakesOnlyTheFallen()
    {
        var vault = SpawnVault();
        var animal = SSpawnAtPosition(Mob, At(1, 0));
        Damage(animal, LethalDamage);

        var hidden = SpawnBody(Human, 1, 0, MobState.Dead);
        Lock(hidden);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_vault.TryStore(vault, SpawnBody(Human, 1, 0, MobState.Alive)), Is.False, "A healthy human");
            Assert.That(_vault.TryStore(vault, animal), Is.False, "A dead animal");
            Assert.That(_vault.TryStore(vault, hidden), Is.False, "A body in a locker");

            Assert.That(_vault.TryStore(vault, SpawnBody(Human, 1, 0, MobState.Dead)), Is.True);
            Assert.That(_vault.TryStore(vault, SpawnBody(Human, 1, 0, MobState.Critical)), Is.True);
            Assert.That(_vault.TryStore(vault, SpawnBody(Human, 1, 0, MobState.Dead)), Is.False, "The third body");

            Damage(vault, LethalDamage);
            Assert.That(_vault.TryStore(vault, SpawnBody(Human, 1, 0, MobState.Dead)), Is.False, "The vault is dead");
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void PlayerInsideCanGhost()
    {
        var vault = SpawnVault();
        var body = SpawnBody(Human, 1, 0, MobState.Critical);
        var mind = _mind.CreateMind(null);
        _mind.TransferTo(mind, body);
        Assert.That(_vault.TryStore(vault, body), Is.True);

        Assert.That(_ghost.OnGhostAttempt(mind, true), Is.True);

        var ghost = mind.Comp.CurrentEntity!.Value;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SEntMan.HasComponent<GhostComponent>(ghost), Is.True);
            Assert.That(SComp<TransformComponent>(ghost).ParentUid, Is.EqualTo(Ground.Owner));
            Assert.That(SEntMan.IsPaused(ghost), Is.False, "The ghost can not leave");
            Assert.That(IsInside(vault, body), Is.True);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    [TestOf(typeof(BodySwallowSystem))]
    public async Task WoundStopsSwallowing(bool wounded)
    {
        EntityUid swallower = default;
        EntityUid body = default;

        await Server.WaitAssertion(() =>
        {
            swallower = SSpawnAtPosition(Swallower, At(0, 0));
            body = SpawnBody(Human, 1, 0, MobState.Dead);

            var ev = new UserActivateInWorldEvent(swallower, body, false);
            SEntMan.EventBus.RaiseLocalEvent(swallower, ev);
            Assert.That(ev.Handled, Is.True);
        });

        await RunServer(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(swallower, body), Is.False, "There is no time to save the body");
            if (wounded)
                Damage(swallower, 10f);
        });

        await RunServer(2f);
        await Server.WaitAssertion(() => Assert.That(IsInside(swallower, body), Is.EqualTo(!wounded)));
    }

    private Entity<BodyVaultComponent> SpawnVault()
    {
        return SEntity<BodyVaultComponent>(SSpawnAtPosition(Vault, At(0, 0)));
    }

    /// <summary>
    /// Прячет сущность в новый шкаф и возвращает его.
    /// </summary>
    private EntityUid Lock(EntityUid uid)
    {
        var locker = SSpawnAtPosition(null, At(3, 0));
        Assert.That(_container.Insert(uid, _container.EnsureContainer<Container>(locker, "storage")), Is.True);
        return locker;
    }

    private void AssertReleased(EntityUid body)
    {
        Assert.That(SComp<TransformComponent>(body).ParentUid, Is.EqualTo(Ground.Owner));
        Assert.That(GetPaused(), Is.Empty, "Time still stands for some parts of the body");
    }

    private List<EntityUid> GetPaused()
    {
        return SEntMan.AllEntities<TransformComponent>()
            .Where(ent => ent.Comp.MapUid == Ground.Owner && SEntMan.IsPaused(ent))
            .Select(ent => ent.Owner)
            .ToList();
    }

    private Condition GetCondition(EntityUid body)
    {
        return new Condition(
            SComp<MobStateComponent>(body).CurrentState,
            _damageable.GetTotalDamage(body).Float(),
            _bloodstream.GetBloodLevel(body),
            SComp<PerishableComponent>(body).RotAccumulator.TotalSeconds);
    }

    /// <summary>
    /// Всё, что со временем меняется у лежащего на земле.
    /// </summary>
    private readonly record struct Condition(MobState State, float Damage, float Blood, double Rot);
}
