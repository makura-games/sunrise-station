using Content.IntegrationTests.Fixtures;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._Sunrise.Temperature;

/// <summary>
/// Испорченная температура одной сущности не должна попадать в воздух и останавливать теплообмен остальных.
/// </summary>
[TestOf(typeof(TemperatureSystem))]
public sealed class InvalidTemperatureTest : GameTest
{
    private const string Broken = "SunriseTemperatureTestBroken";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Broken}
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Temperature
    temperature: NaN
  - type: TemperatureSpeed
    thresholds:
      293: 0.8
    currentSpeedModifier: 0.8
";

    [Test]
    public async Task InvalidTemperatureIsReset()
    {
        var map = await Pair.CreateTestMap();

        // Ошибка в логе здесь ожидаема: по ней ищут, какая сущность испортилась.
        Pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;

        EntityUid uid = default;
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = 400f };

        await Server.WaitPost(() => uid = SEntMan.SpawnEntity(Broken, map.GridCoords));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TemperatureComponent>(uid).Temperature, Is.NaN));

        await Server.WaitPost(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(uid);
            air.AdjustMoles(Gas.Oxygen, 50f);

            for (var i = 0; i < 2; i++)
            {
                var ev = new AtmosExposedUpdateEvent(xform.Coordinates, air, xform, 1f, 2f);
                SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
            }
        });

        await Server.WaitAssertion(() =>
        {
            var temperature = SEntMan.GetComponent<TemperatureComponent>(uid);
            var speed = SEntMan.GetComponent<TemperatureSpeedComponent>(uid);

            Assert.That(speed.CurrentSpeedModifier, Is.Null, "Старое замедление должно сняться вместе с испорченной температурой.");
            Assert.That(temperature.Temperature, Is.InRange(Atmospherics.T20C, 400f));
            Assert.That(air.Temperature, Is.InRange(Atmospherics.T20C, 400f));
        });

        Pair.ServerLogHandler.FailureLevel = LogLevel.Error;
    }
}
