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
        EntityUid target = default;

        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ticker.StartGameRule(ticker.AddGameRule(ClockworkRule));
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
