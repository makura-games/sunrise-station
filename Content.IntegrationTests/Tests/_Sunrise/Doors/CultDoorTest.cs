using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.BloodCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Doors;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Sunrise.Doors;

[TestFixture]
public sealed class CultDoorTest
{
    [Test]
    public async Task RunicAirlockAllowsOwnCultAndConstructsWithoutHarmingOnCanOpen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var doorSys = server.System<SharedDoorSystem>();
        var powerReceiverSys = server.System<PowerReceiverSystem>();
        var damageSys = server.System<DamageableSystem>();
        var stunSys = server.System<SharedStunSystem>();
        var map = await pair.CreateTestMap();
        EntityUid bloodDoor = default, outsider = default, bloodCultist = default, construct = default, clockCultist = default;
        var beforeCanOpen = 0f;
        var afterCanOpen = 0f;
        var beforeTryOpen = 0f;
        var outsiderCanOpen = true;
        var outsiderTryOpen = true;
        var canOpenBloodCultist = false;
        var canOpenConstruct = false;
        var canOpenClockCultist = true;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
            bloodDoor = em.SpawnEntity("AirlockGlassCult", map.GridCoords);
            powerReceiverSys.SetNeedsPower(bloodDoor, false);
            outsider = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(0, 2)));
            bloodCultist = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<BloodCultistComponent>(bloodCultist);
            construct = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ConstructComponent>(construct);
            clockCultist = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(clockCultist);
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            var dmgComp = em.GetComponent<DamageableComponent>(outsider);
            beforeCanOpen = damageSys.GetPositiveDamage((outsider, dmgComp)).GetTotal().Float();
            outsiderCanOpen = doorSys.CanOpen(bloodDoor, user: outsider);
            afterCanOpen = damageSys.GetPositiveDamage((outsider, dmgComp)).GetTotal().Float();
            canOpenBloodCultist = doorSys.CanOpen(bloodDoor, user: bloodCultist);
            canOpenConstruct = doorSys.CanOpen(bloodDoor, user: construct);
            canOpenClockCultist = doorSys.CanOpen(bloodDoor, user: clockCultist);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(canOpenBloodCultist, Is.True);
            Assert.That(canOpenConstruct, Is.True);
            Assert.That(canOpenClockCultist, Is.False);
            Assert.That(outsiderCanOpen, Is.False);
            Assert.That(afterCanOpen, Is.EqualTo(beforeCanOpen));
            Assert.That(stunSys.IsParalyzed(outsider), Is.False);
        });

        await server.WaitPost(() =>
        {
            var dmgComp = em.GetComponent<DamageableComponent>(outsider);
            beforeTryOpen = damageSys.GetPositiveDamage((outsider, dmgComp)).GetTotal().Float();
            outsiderTryOpen = doorSys.TryOpen(bloodDoor, user: outsider);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(outsiderTryOpen, Is.False);
            Assert.That(damageSys.GetPositiveDamage((outsider, em.GetComponent<DamageableComponent>(outsider))).GetTotal().Float(),
                Is.EqualTo(beforeTryOpen));
            Assert.That(stunSys.IsParalyzed(outsider), Is.True);
            Assert.That(em.GetComponent<PhysicsComponent>(outsider).LinearVelocity.LengthSquared(), Is.GreaterThan(0f));
            Assert.That(em.GetComponent<CultDoorComponent>(bloodDoor).DenyPopup, Is.Null);
        });

        await pair.CleanReturnAsync();
    }
}
