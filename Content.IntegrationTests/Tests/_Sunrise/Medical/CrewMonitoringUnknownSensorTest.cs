using System.Reflection;
using Content.Server.Medical.CrewMonitoring;
using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Medical.SuitSensors;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Medical;

[TestFixture]
public sealed class CrewMonitoringUnknownSensorTest
{
    private static readonly MethodInfo ShouldSkipMethod = typeof(CrewMonitoringConsoleSystem).GetMethod(
        "ShouldSkipUnknownSensorForAlert",
        BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Test]
    public async Task UnknownSensorsAreSkippedOnlyWhenIgnoreSettingEnabled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var console = server.System<CrewMonitoringConsoleSystem>();
        var owner = NetEntity.Invalid;

        await server.WaitPost(() =>
        {
            var uid = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            owner = entMan.GetNetEntity(uid);
        });

        try
        {
            var enabledAlert = new CrewMonitoringCorpseAlertComponent { IgnoreUnknownSensors = true };

            bool ShouldSkipWhenEnabled(string name, bool hasKnownName, NetEntity? ownerUid = null)
            {
                var sensor = new SuitSensorStatus(ownerUid ?? owner, NetEntity.Invalid, name, string.Empty, string.Empty, [], null)
                {
                    HasKnownName = hasKnownName,
                };

                return (bool) ShouldSkipMethod.Invoke(console, [sensor, enabledAlert])!;
            }

            Assert.Multiple(() =>
            {
                Assert.That(ShouldSkipWhenEnabled("Unknown", true), Is.False, "Известный владелец с именем Unknown должен обрабатываться.");
                Assert.That(ShouldSkipWhenEnabled("Unknown", false), Is.True, "Резервное имя Unknown должно пропускаться при включённой настройке.");
                Assert.That(ShouldSkipWhenEnabled(string.Empty, true), Is.True, "Пустое имя должно пропускаться при включённой настройке.");
                Assert.That(ShouldSkipWhenEnabled("Known", true), Is.False, "Известное имя должно обрабатываться.");
                Assert.That(ShouldSkipWhenEnabled("Known", false), Is.True, "Неизвестный владелец должен пропускаться при включённой настройке.");
                Assert.That(ShouldSkipWhenEnabled("Known", true, NetEntity.Invalid), Is.True, "Отсутствующая сущность владельца должна считаться неизвестным датчиком.");
            });

            var disabledAlert = new CrewMonitoringCorpseAlertComponent { IgnoreUnknownSensors = false };

            bool ShouldSkipWhenDisabled(string name, bool hasKnownName, NetEntity? ownerUid = null)
            {
                var sensor = new SuitSensorStatus(ownerUid ?? owner, NetEntity.Invalid, name, string.Empty, string.Empty, [], null)
                {
                    HasKnownName = hasKnownName,
                };

                return (bool) ShouldSkipMethod.Invoke(console, [sensor, disabledAlert])!;
            }

            Assert.Multiple(() =>
            {
                Assert.That(ShouldSkipWhenDisabled("Unknown", false), Is.False, "При выключенной настройке неизвестный датчик не должен пропускаться.");
                Assert.That(ShouldSkipWhenDisabled(string.Empty, true), Is.False, "При выключенной настройке пустое имя не должно пропускаться специальной логикой игнора.");
                Assert.That(ShouldSkipWhenDisabled("Known", true), Is.False, "Известный датчик должен обрабатываться.");
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }
}
