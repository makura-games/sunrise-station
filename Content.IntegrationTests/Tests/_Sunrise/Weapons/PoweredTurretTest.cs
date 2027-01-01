using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Weapons.PointDefense;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

/// <summary>Проверяет остановку и возобновление автоматического наведения при изменении питания.</summary>
[TestOf(typeof(SunrisePoweredTurretSystem))]
[NonParallelizable]
public sealed class PoweredTurretTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("ShuttleGunDravon")]
    [TestCase("SunriseShuttleGunTarnyx")]
    public async Task ChargingLoadRampResumesWithoutAnotherPowerEvent(string prototype)
    {
        var map = await Pair.CreateTestMap();
        var suspendedDuringRamp = false;
        var resumed = false;
        await Server.WaitPost(() =>
        {
            var turret = SEntMan.SpawnEntity(prototype, map.MapCoords);
            var receiver = SEntMan.GetComponent<ApcPowerReceiverComponent>(turret);
            var htn = SEntMan.GetComponent<HTNComponent>(turret);

            // Событие приходит после роста нагрузки на зарядку, до перерасчёта сети.
            receiver.Load = 2100;
            receiver.NetworkLoad.ReceivingPower = 100;
            receiver.Powered = true;
            var battery = new ApcPowerReceiverBatteryChangedEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref battery);
            suspendedDuringRamp = !htn.Enabled;

            // Внутренняя батарея сохраняла Powered=true, поэтому нового события может не быть.
            receiver.NetworkLoad.ReceivingPower = 2100;
            SEntMan.System<SunrisePoweredTurretSystem>().Update(0.25f);
            resumed = htn.Enabled;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(suspendedDuringRamp, Is.True);
            Assert.That(resumed, Is.True);
        });
    }

    [TestCase("ShuttleGunDravon")]
    [TestCase("SunriseShuttleGunTarnyx")]
    [TestCase("ShuttleGunAutocannon")]
    public async Task ExternalPowerControlsAutomaticTargeting(string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid turret = default;
        await Server.WaitPost(() => turret = SEntMan.SpawnEntity(prototype, map.MapCoords));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<HTNComponent>(turret).Enabled, Is.False);
            Assert.That(SEntMan.HasComponent<NPCRangedCombatComponent>(turret), Is.False);
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(turret, false);
            var power = new PowerChangedEvent(true, 100);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref power);
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<HTNComponent>(turret).Enabled, Is.True));

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<NPCRangedCombatComponent>(turret).Target = turret;
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(turret, true);
            // Переход на внутреннюю батарею не должен сохранять автоматическое наведение.
            var battery = new ApcPowerReceiverBatteryChangedEvent(true);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref battery);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<HTNComponent>(turret).Enabled, Is.False);
            Assert.That(SEntMan.HasComponent<NPCRangedCombatComponent>(turret), Is.False);
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(turret, false);
            var battery = new ApcPowerReceiverBatteryChangedEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref battery);
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<HTNComponent>(turret).Enabled, Is.True));
    }
}
