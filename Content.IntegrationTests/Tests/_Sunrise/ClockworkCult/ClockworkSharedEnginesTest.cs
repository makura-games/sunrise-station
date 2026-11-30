using Content.Server.Power.EntitySystems;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Bible;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Bible.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSharedEnginesTest
{
    private static readonly EntProtoId ClockworkRule = "ClockworkCult";

    [TestPrototypes]
    private const string ConfiguredShellPrototypes = """
- type: entity
  id: SunriseTestConfiguredClockworkRole
  parent: MindRoleClockworkCultist

- type: entity
  id: SunriseTestConfiguredMarauder
  parent: SunriseMobClockworkMarauder
  components:
  - type: ClockworkCultist
    mindRoleCultistPrototypeId: SunriseTestConfiguredClockworkRole
""";

    [Test]
    public async Task ShellUsesConfiguredPenalty()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default;
        EntityUid shell = default;
        EntityUid vessel = default;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            shell = em.SpawnEntity("SunriseMarauderShell", map.GridCoords);
            vessel = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
            em.GetComponent<MarauderShellComponent>(shell).NonCultistPenaltyDuration = TimeSpan.FromSeconds(3);
        });

        await server.WaitAssertion(() =>
        {
            var system = server.System<Content.Server._Sunrise.ClockworkCult.Mobs.MarauderShellSystem>();
            var component = em.GetComponent<MarauderShellComponent>(shell);
            Assert.That(system.CanInsertVessel((shell, component), user, vessel, quiet: true), Is.False);
            Assert.That(em.HasComponent<Content.Shared.Jittering.JitteringComponent>(user), Is.False);
            Assert.That(server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().HasStatusEffect(user, Content.Shared.Speech.EntitySystems.StutteringSystem.StutterEffect), Is.False);
        });

        await server.WaitPost(() =>
        {
            var system = server.System<Content.Server._Sunrise.ClockworkCult.Mobs.MarauderShellSystem>();
            Assert.That(system.TryInsertVessel((shell, em.GetComponent<MarauderShellComponent>(shell)), user, vessel), Is.False);
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<Content.Shared.Jittering.JitteringComponent>(user), Is.True);
            Assert.That(server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().HasStatusEffect(user, Content.Shared.Speech.EntitySystems.StutteringSystem.StutterEffect), Is.True);
            Assert.That(em.EntityExists(shell) && em.EntityExists(vessel), Is.True);
        });
        await pair.RunSeconds(0.75f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<Content.Shared.Jittering.JitteringComponent>(user), Is.False);
            Assert.That(server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().HasStatusEffect(user, Content.Shared.Speech.EntitySystems.StutteringSystem.StutterEffect), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ShellSpawnsMobAndTransfersMind(bool scarab)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid shell = default;
        EntityUid mind = default;
        EntityUid vessel = default;

        await server.WaitPost(() =>
        {
            var minds = server.System<Content.Shared.Mind.SharedMindSystem>();
            shell = em.SpawnEntity(scarab ? "SunriseCogscarabShell" : "SunriseMarauderShell", map.GridCoords);
            var expectedSound = scarab ? "/Audio/_Sunrise/ClockworkCult/constructform.ogg" : "/Audio/Machines/twobeep.ogg";
            if (scarab)
                em.GetComponent<CogscarabShellComponent>(shell).BootSound = new Robust.Shared.Audio.SoundPathSpecifier(expectedSound);
            else
                em.GetComponent<MarauderShellComponent>(shell).FormSound = new Robust.Shared.Audio.SoundPathSpecifier(expectedSound);
            var (mindUid, _) = minds.CreateMind(null, "Проверка оболочки");
            mind = mindUid;
            if (scarab)
            {
                minds.TransferTo(mind, shell);
            }
            else
            {
                var cultist = em.SpawnEntity("MobHuman", map.GridCoords);
                em.AddComponent<ClockworkCultistComponent>(cultist);
                vessel = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
                em.GetComponent<MarauderShellComponent>(shell).MarauderPrototype = "SunriseTestConfiguredMarauder";
                minds.TransferTo(mind, vessel);
                // Проверяем ветку назначения роли оболочкой для души без уже существующей культовой роли.
                server.System<Content.Shared.Roles.SharedRoleSystem>().MindRemoveRole<ClockworkCultistRoleComponent>(mind);
                Assert.That(server.System<Content.Server._Sunrise.ClockworkCult.Mobs.MarauderShellSystem>()
                    .TryInsertVessel((shell, em.GetComponent<MarauderShellComponent>(shell)), cultist, vessel), Is.True);
            }

            var soundFound = false;
            var sounds = em.EntityQueryEnumerator<Robust.Shared.Audio.Components.AudioComponent>();
            while (sounds.MoveNext(out var audio))
            {
                if (audio.FileName == expectedSound)
                    soundFound = true;
            }
            Assert.That(soundFound, Is.True, "Оболочка должна передать настроенный звук в AudioSystem.");
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var body = em.GetComponent<Content.Shared.Mind.MindComponent>(mind).OwnedEntity;
            Assert.That(body, Is.Not.Null);
            Assert.That(em.GetComponent<MetaDataComponent>(body!.Value).EntityPrototype?.ID,
                Is.EqualTo(scarab ? "SunriseMobCogscarab" : "SunriseTestConfiguredMarauder"));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(body.Value), Is.True);
            if (!scarab)
            {
                var roles = em.GetComponent<Content.Shared.Mind.MindComponent>(mind).MindRoleContainer.ContainedEntities;
                Assert.That(System.Linq.Enumerable.Any(roles, role =>
                    em.GetComponent<MetaDataComponent>(role).EntityPrototype?.ID == "SunriseTestConfiguredClockworkRole"), Is.True);
            }
            Assert.That(em.EntityExists(shell), Is.False);
            if (!scarab)
                Assert.That(em.EntityExists(vessel), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SharedEngineChecksDoNotMutateStateTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid door = default;
        EntityUid user = default;

        await server.WaitAssertion(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            door = entMan.SpawnEntity("PinionAirlock", map.GridCoords.Offset(new System.Numerics.Vector2(4, 0)));
            server.System<PowerReceiverSystem>().SetNeedsPower(door, false);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var damageable = entMan.GetComponent<DamageableComponent>(user);
            var damage = server.System<DamageableSystem>();
            var before = damage.GetPositiveDamage((user, damageable)).GetTotal();

            Assert.That(server.System<SharedDoorSystem>().CanOpen(door, user: user, quiet: true), Is.False);
            Assert.That(damage.GetPositiveDamage((user, damageable)).GetTotal(), Is.EqualTo(before),
                "Проверка двери не должна наказывать пользователя.");
            Assert.That(server.System<SharedDoorSystem>().TryOpen(door, user: user), Is.False);
            Assert.That(damage.GetPositiveDamage((user, damageable)).GetTotal(), Is.GreaterThan(before));

            var disguised = entMan.SpawnEntity("ChairWood", map.GridCoords);
            var comp = entMan.AddComponent<DisguisableComponent>(disguised);
            comp.DisguisePrototypes.Add("TableWood");
            var strap = entMan.GetComponent<StrapComponent>(disguised);
            server.System<SharedBuckleSystem>().StrapSetEnabled(disguised, false, strap);
            var disguise = server.System<DisguiseSystem>();
            var metadata = server.System<MetaDataSystem>();
            metadata.SetEntityName(disguised, "Первое имя");
            Assert.That(disguise.TryDisguise(disguised, "TableWood"), Is.True);
            var healing = new DamageSpecifier();
            healing.DamageDict["Blunt"] = -5;
            var healed = new DamageDealtEvent(healing, null, false);
            entMan.EventBus.RaiseLocalEvent(disguised, ref healed);
            Assert.That(disguise.IsDisguised(disguised), Is.True);
            Assert.That(disguise.TryRevealDisguise(disguised), Is.True);
            Assert.That(strap.Enabled, Is.False);
            metadata.SetEntityName(disguised, "Второе имя");
            Assert.That(disguise.TryDisguise(disguised, "TableWood"), Is.True);
            entMan.RemoveComponent<DisguisableComponent>(disguised);
            Assert.That(entMan.GetComponent<MetaDataComponent>(disguised).EntityName, Is.EqualTo("Второе имя"));
            Assert.That(strap.Enabled, Is.False);

            var bible = entMan.SpawnEntity("Bible", map.GridCoords);
            entMan.AddComponent<BibleUserComponent>(user);
            var target = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<BibleComponent>(bible);
            Assert.That(server.System<SunriseBiblePrayerSystem>().CanStartPrayer((bible, null), user, target), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PrayerRechecksChaplainAfterDoAfterTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ticker = server.System<GameTicker>();
        EntityUid rule = default;
        EntityUid target = default;

        await server.WaitAssertion(() =>
        {
            rule = ticker.AddGameRule(ClockworkRule);
            ticker.StartGameRule(rule);
            var chaplain = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.AddComponent<BibleUserComponent>(chaplain);
            var bible = entMan.SpawnEntity("Bible", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(chaplain, bible), Is.True);
            target = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(target, giveConversionItem: false), Is.True);
            Assert.That(server.System<SunriseBiblePrayerSystem>().TryStartPrayer((bible, null), chaplain, target,
                TimeSpan.FromSeconds(0.2), quiet: true), Is.True);
            entMan.RemoveComponent<BibleUserComponent>(chaplain);
        });

        await pair.RunSeconds(1);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<ClockworkCultistComponent>(target), Is.True));
        await server.WaitPost(() =>
        {
            ticker.EndGameRule(rule);
            entMan.DeleteEntity(rule);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EquipmentSelfHitSharesCooldownAndPreservesPauseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid weapon = default;
        EntityUid user = default;
        TimeSpan expiry = default;

        await server.WaitAssertion(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            weapon = entMan.SpawnEntity("SunriseRatvarianSpear", map.GridCoords);
            var comp = entMan.GetComponent<RestrictedFactionEquipmentComponent>(weapon);
            var system = server.System<FactionEquipmentSystem>();
            var damageable = entMan.GetComponent<DamageableComponent>(user);
            var damage = server.System<DamageableSystem>();
            system.ApplyPenalty((weapon, comp), user, selfHit: true);
            var first = damage.GetPositiveDamage((user, damageable)).GetTotal();
            Assert.That(first.Float(), Is.GreaterThan(0f));
            system.ApplyPenalty((weapon, comp), user, selfHit: true);
            Assert.That(damage.GetPositiveDamage((user, damageable)).GetTotal(), Is.EqualTo(first));
            system.ApplyPenalty((weapon, comp), user);
            Assert.That(damage.GetPositiveDamage((user, damageable)).GetTotal(), Is.EqualTo(first));
            expiry = comp.UserPenaltyCooldowns[user];
            server.System<MetaDataSystem>().SetEntityPaused(weapon, true);
        });

        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            server.System<MetaDataSystem>().SetEntityPaused(weapon, false);
            var comp = entMan.GetComponent<RestrictedFactionEquipmentComponent>(weapon);
            Assert.That(comp.UserPenaltyCooldowns[user], Is.GreaterThan(expiry + TimeSpan.FromSeconds(0.9)));
        });
        await pair.CleanReturnAsync();
    }
}
