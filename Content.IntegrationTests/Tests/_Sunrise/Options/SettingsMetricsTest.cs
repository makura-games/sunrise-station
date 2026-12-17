using System.IO;
using System.Text;
using Content.Shared._Sunrise.Options;
using Content.Shared._Sunrise.SunriseCCVars;
using Prometheus;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Options;

[TestFixture, NonParallelizable]
public sealed class SettingsMetricsTest
{
    [Test]
    public async Task ConnectedClientReportsSettings()
    {
        var before = await ReadOnlineRespondents();
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Fresh = true,
            Destructive = true,
        });
        await pair.RunTicksSync(10);
        await pair.SyncTicks(targetDelta: 1);

        var network = (IEntityNetworkManager) pair.Client.EntMan;
        await pair.Client.WaitPost(() =>
        {
            network.SendSystemNetworkMessage(new SettingsMetricsResponseEvent(-1, SettingsMetricsCatalog.Version, []));
            network.SendSystemNetworkMessage(new SettingsMetricsResponseEvent(-1, SettingsMetricsCatalog.Version,
                new ushort[SettingsMetricsCatalog.Settings.Length]));
        });
        await pair.RunTicksSync(5);

        using var stream = new MemoryStream();
        await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream);
        var metrics = Encoding.UTF8.GetString(stream.ToArray());
        var duringConnection = await ReadOnlineRespondents();
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(duringConnection, Is.EqualTo(before + 1));
            Assert.That(metrics, Does.Contain("setting=\"" + SunriseCCVars.TTSClientEnabled.Name + "\""));
            Assert.That(metrics, Does.Contain("setting=\"" + SettingsMetricsCatalog.Settings[0].Name + "\""));
            Assert.That(metrics, Does.Contain("setting=\"input.binding.MoveUp\",value=\"W\""));
        });

        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<Robust.Shared.Network.IClientNetManager>()
            .ClientDisconnect("Settings metrics test"));
        await pair.RunTicksSync(10);

        var afterDisconnect = await ReadOnlineRespondents();
        await pair.Server.WaitAssertion(() => Assert.That(afterDisconnect, Is.EqualTo(before)));
        await pair.CleanReturnAsync();
    }

    private static async Task<int> ReadOnlineRespondents()
    {
        using var stream = new MemoryStream();
        await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream);
        var metrics = Encoding.UTF8.GetString(stream.ToArray());
        const string prefix = "sunrise_player_settings_respondents{population=\"online\"} ";
        foreach (var line in metrics.Split('\n'))
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
                return int.Parse(line[prefix.Length..], System.Globalization.CultureInfo.InvariantCulture);
        }

        return 0;
    }
}
