#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Helpers;

/// <summary>
/// Общее для тестов гнёзд, волн и рудных жил: игроки, мобы без поведения и тела.
/// </summary>
public abstract class SurfaceFixture : GroundFixture
{
    protected const string Mob = "SunriseSurfaceTestMob";
    protected const string Player = "SunriseSurfaceTestPlayer";
    protected const string Ghost = "MobObserver";
    protected const string Vehicle = "SunriseSurfaceTestVehicle";

    /// <summary>
    /// Урон, которого не переживут ни мобы, ни машины, ни гнёзда.
    /// </summary>
    protected const float LethalDamage = 1000f;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<StackPrototype> Tickets = "SalvageTicket";

    [TestPrototypes]
    private const string SurfacePrototypes = $@"
- type: entity
  id: {Mob}
  components:
  - type: Damageable
  - type: Injurable
    damageContainer: Biological
  - type: MobState
  - type: MobThresholds
    thresholds:
      0: Alive
      100: Dead
    triggersAlerts: false
  - type: Physics
    bodyType: KinematicController
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.35
        mask:
        - MobMask
        layer:
        - MobLayer

- type: entity
  parent: {Mob}
  id: {Player}
  components:
  - type: ComplexInteraction
  - type: DoAfter
  - type: Hands
    hands:
      hand_right:
        location: Right
      hand_left:
        location: Left
    sortedHands:
    - hand_right
    - hand_left
  - type: Puller
  - type: InputMover

- type: entity
  parent: {Mob}
  id: {Vehicle}
  components:
  - type: ComplexInteraction
  - type: DoAfter
  - type: Puller
    needsHands: false
  - type: InputMover
  - type: Vehicle
  - type: ContainerVehicle
    containerId: driver
  - type: ContainerContainer
    containers:
      driver: !type:ContainerSlot
";

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;

    /// <summary>
    /// Создаёт сущность, которой управляет новый игрок.
    /// </summary>
    protected async Task<EntityUid> AddPlayer(int x, int y, string prototype = Player)
    {
        var session = await Server.AddDummySession();
        var uid = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            uid = SSpawnAtPosition(prototype, At(x, y));
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, uid), Is.True);
        });

        return uid;
    }

    /// <summary>
    /// Наносит урон, а отрицательный лечит или чинит.
    /// </summary>
    protected void Damage(EntityUid target, float amount, EntityUid? origin = null)
    {
        var damage = new DamageSpecifier(SProtoMan.Index(Blunt), amount);
        _damageable.ChangeDamage(target, damage, ignoreResistances: true, origin: origin, ignoreVariance: true);
    }

    /// <summary>
    /// Создаёт тело и доводит его до нужного состояния.
    /// </summary>
    protected EntityUid SpawnBody(string prototype, int x, int y, MobState state)
    {
        var body = SSpawnAtPosition(prototype, At(x, y));
        WoundTo(body, state);
        return body;
    }

    /// <summary>
    /// Ранит здорового гуманоида до нужного состояния, но не разрывает его на части.
    /// </summary>
    protected void WoundTo(EntityUid body, MobState state)
    {
        if (state != MobState.Alive)
            Damage(body, state == MobState.Dead ? 250f : 130f);

        Assert.That(SComp<MobStateComponent>(body).CurrentState, Is.EqualTo(state));
    }

    protected bool IsInside(EntityUid container, EntityUid body)
    {
        return SComp<TransformComponent>(body).ParentUid == container;
    }

    /// <summary>
    /// Все сущности прототипа на карте теста, в том числе лежащие внутри других.
    /// </summary>
    protected List<EntityUid> Find(string prototype)
    {
        var found = new List<EntityUid>();

        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapUid == Ground.Owner && meta.EntityPrototype?.ID == prototype)
                found.Add(uid);
        }

        return found;
    }

    /// <summary>
    /// Сколько тикетов утилизаторов у игрока в руках.
    /// </summary>
    protected int CountTickets(EntityUid player)
    {
        var count = 0;
        foreach (var item in _hands.EnumerateHeld(player))
        {
            if (STryComp<StackComponent>(item, out var stack) && stack.StackTypeId == Tickets)
                count += stack.Count;
        }

        return count;
    }

    /// <summary>
    /// Прокручивает время только на сервере: клиент в этих тестах не участвует.
    /// </summary>
    protected async Task RunServer(float seconds)
    {
        await Server.WaitRunTicks(Pair.SecondsToTicks(seconds));
    }
}
