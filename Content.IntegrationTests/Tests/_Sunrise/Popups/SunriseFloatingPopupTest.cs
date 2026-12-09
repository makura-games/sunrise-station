#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Content.Shared._Sunrise.Popups;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Client.GameObjects;
using Robust.Shared;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Replays;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;
using PopupSender = Content.Server._Sunrise.Popups.SunriseFloatingPopupSystem;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

[TestFixture]
[NonParallelizable]
public sealed partial class SunriseFloatingPopupTest
{
    [Test]
    public async Task StylesAreRegistered()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var styles = pair.Server.System<SunriseFloatingPopupStyleSystem>();
            // Пул также загружает тестовые типы других фикстур; обязательные стили проверяем для игровых типов.
            string[] damageTypes =
            [
                "Blunt", "Slash", "Piercing", "Heat", "Cold", "Shock", "Poison", "Radiation",
                "Asphyxiation", "Bloodloss", "Cellular", "Caustic", "Structural", "Holy", "Mangleness",
            ];
            foreach (var damageType in damageTypes)
            {
                var style = styles.GetDamageStyle(damageType);
                Assert.That(style.DamageType?.Id, Is.EqualTo(damageType));
                Assert.That(style.Icon != null || style.Glyph != SunriseFloatingPopupGlyph.None, Is.True, damageType);
            }

            Assert.That(styles.ResolveStyle("SunriseFloatingPopupHealing").Glyph, Is.EqualTo(SunriseFloatingPopupGlyph.Cross));
            Assert.That(styles.ResolveStyle("SunriseFloatingPopupClockworkPower").Glyph, Is.EqualTo(SunriseFloatingPopupGlyph.Gear));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnknownStyleUsesFallback()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var styles = pair.Client.System<SunriseFloatingPopupStyleSystem>();
            var fallback = styles.ResolveStyle("SunriseFloatingPopupMissing");
            Assert.That(fallback.ID, Is.EqualTo(SunriseFloatingPopupStyleSystem.FallbackStyle.Id));
            Assert.That(fallback.Icon, Is.Null);
            Assert.That(styles.ResolveStyle(default).ID, Is.EqualTo(fallback.ID));
            Assert.That(fallback.AccentColor, Is.EqualTo(Color.FromHex("#C2CAD6")));
            Assert.That(styles.GetDamageStyle("SunriseUnknownDamage").ID, Is.EqualTo(fallback.ID));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GroupTransportPreservesEntries()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var received = new List<SunriseFloatingPopupEvent>();
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid source = default;
        var entries = TestEntries();
        var expected = entries.ToArray();
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                source = pair.Server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                pair.Server.System<PopupSender>().Show(source, entries, Filter.SinglePlayer(pair.Player!));
                // Массив вызывающей стороны не должен менять уже отправленную группу и её запись в реплее.
                entries[0] = default;
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(1));
                Assert.That(received[0].Source, Is.EqualTo(pair.Server.EntMan.GetNetEntity(source)));
                Assert.That(received[0].Entries, Is.EqualTo(expected));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(source));
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecipientFilterIsPreserved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var received = new List<SunriseFloatingPopupEvent>();
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid source = default;
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                source = pair.Server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                pair.Server.System<PopupSender>().Show(source, TestEntries(), Filter.Empty());
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() => Assert.That(received, Is.Empty));
            await pair.Server.WaitPost(() =>
                pair.Server.System<PopupSender>().Show(source, TestEntries(), Filter.SinglePlayer(pair.Player!)));
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() => Assert.That(received, Has.Count.EqualTo(1)));
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(source));
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmptyZeroAndDeletedSourcesAreIgnored()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var received = new List<SunriseFloatingPopupEvent>();
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                var source = pair.Server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                var popup = pair.Server.System<PopupSender>();
                var filter = Filter.SinglePlayer(pair.Player!);
                popup.Show(source, [], filter);
                popup.Show(source, [new("SunriseFloatingPopupDamageBlunt", FixedPoint2.Zero, "Blunt")], filter);
                pair.Server.EntMan.DeleteEntity(source);
                popup.Show(source, TestEntries(), filter);
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() => Assert.That(received, Is.Empty));
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnknownStylePreservesAmountAndDamageType()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var received = new List<SunriseFloatingPopupEvent>();
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid source = default;
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                source = pair.Server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                pair.Server.System<PopupSender>().Show(source,
                    [new("SunriseFloatingPopupMissing", -5, "Blunt"), new("SunriseFloatingPopupHealing", 0)],
                    Filter.SinglePlayer(pair.Player!));
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(1));
                Assert.That(received[0].Entries, Is.EqualTo(new SunriseFloatingPopupEntry[]
                {
                    new(SunriseFloatingPopupStyleSystem.FallbackStyle, -5, "Blunt"),
                }));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(source));
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PrivateGroupIsRecordedByClientAndCanBeDispatchedFromReplay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var server = pair.Server;
        var clientRecorder = client.ResolveDependency<IReplayRecordingManager>();
        var serverRecorder = server.ResolveDependency<IReplayRecordingManager>();
        var clientFiles = client.ResolveDependency<IResourceManager>().UserData;
        var serverFiles = server.ResolveDependency<IResourceManager>().UserData;
        var clientRecording = false;
        var serverRecording = false;
        ReplayRecordingFinished? clientFinished = null, serverFinished = null;
        void OnClientFinished(ReplayRecordingFinished data) => clientFinished = data;
        void OnServerFinished(ReplayRecordingFinished data) => serverFinished = data;

        EntityUid source = default;
        var oldClientEnabled = server.CfgMan.GetCVar(CVars.ReplayClientRecordingEnabled);
        var oldServerEnabled = server.CfgMan.GetCVar(CVars.ReplayServerRecordingEnabled);
        var oldClientBundle = client.CfgMan.GetCVar(CVars.ReplayMakeContentBundle);
        var oldServerBundle = server.CfgMan.GetCVar(CVars.ReplayMakeContentBundle);
        try
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.ReplayClientRecordingEnabled, true));
            await pair.RunTicksSync(10);
            await client.WaitPost(() =>
            {
                // Проверяем данные реплея, а не пакет для загрузчика с метаданными опубликованной сборки.
                client.CfgMan.SetCVar(CVars.ReplayMakeContentBundle, false);
                clientRecorder.RecordingFinished += OnClientFinished;
                clientRecording = clientRecorder.TryStartRecording(clientFiles, "floating-popup-client", overwrite: true);
            });
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.ReplayMakeContentBundle, false);
                server.CfgMan.SetCVar(CVars.ReplayServerRecordingEnabled, true);
                serverRecorder.RecordingFinished += OnServerFinished;
                serverRecording = serverRecorder.TryStartRecording(serverFiles, "floating-popup-server", overwrite: true);
                source = server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            });
            Assert.That(clientRecording && serverRecording, Is.True);
            await server.WaitPost(() =>
                server.System<PopupSender>().Show(source, TestEntries(), Filter.SinglePlayer(pair.Player!)));
            // Ожидаем доставку события и следующий GameState, который сохраняет очередь сообщений в архив.
            await pair.RunTicksSync(20);
        }
        finally
        {
            await client.WaitPost(() =>
            {
                clientRecorder.StopRecording();
                client.CfgMan.SetCVar(CVars.ReplayMakeContentBundle, oldClientBundle);
                clientRecorder.RecordingFinished -= OnClientFinished;
            });
            await server.WaitPost(() =>
            {
                serverRecorder.StopRecording();
                server.CfgMan.SetCVar(CVars.ReplayMakeContentBundle, oldServerBundle);
                server.CfgMan.SetCVar(CVars.ReplayServerRecordingEnabled, oldServerEnabled);
                server.CfgMan.SetCVar(CVars.ReplayClientRecordingEnabled, oldClientEnabled);
                serverRecorder.RecordingFinished -= OnServerFinished;
                if (server.EntMan.EntityExists(source))
                    server.EntMan.DeleteEntity(source);
            });
        }
        await Task.WhenAll(clientRecorder.WaitWriteTasks(), serverRecorder.WaitWriteTasks());
        Assert.That(clientFinished, Is.Not.Null);
        Assert.That(serverFinished, Is.Not.Null);

        var recorded = await ReadFinalizedReplay(clientFinished!, client.ResolveDependency<IRobustSerializer>());
        var serverRecorded = await ReadFinalizedReplay(serverFinished!, server.ResolveDependency<IRobustSerializer>());
        Assert.That(recorded, Has.Count.EqualTo(1));
        Assert.That(recorded[0].Entries, Is.EqualTo(TestEntries()));
        Assert.That(serverRecorded, Is.Empty, "Приватная группа не должна попадать в общий серверный реплей.");

        var replayed = new List<SunriseFloatingPopupEvent>();
        var network = (IEntityNetworkManager) client.EntMan;
        void OnReplay(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                replayed.Add(popup);
        }

        await client.WaitPost(() =>
        {
            network.ReceivedSystemMessage += OnReplay;
            try
            {
                // ReplayPlaybackManager доставляет EntityEventArgs через этот же метод движка.
                ((ClientEntityManager) client.EntMan).DispatchReceivedNetworkMsg(recorded[0]);
            }
            finally
            {
                network.ReceivedSystemMessage -= OnReplay;
            }
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(replayed, Has.Count.EqualTo(1));
            Assert.That(replayed[0].Source, Is.EqualTo(recorded[0].Source));
            Assert.That(replayed[0].Entries, Is.EqualTo(TestEntries()));
        });
        clientFiles.Delete(clientFinished!.Path);
        serverFiles.Delete(serverFinished!.Path);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StyleIndexRefreshesAfterReload()
    {
        // Изменённые прототипы не должны попасть в другую пару из пула.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Destructive = true });
        await pair.Server.WaitPost(() =>
        {
            var changed = new Dictionary<Type, HashSet<string>>();
            pair.Server.ProtoMan.LoadString("""
                - type: sunriseFloatingPopupStyle
                  id: SunriseFloatingPopupDamageBlunt
                  damageType: Slash
                  accentColor: "#EAA15B"
                  glyph: Impact
                - type: sunriseFloatingPopupStyle
                  id: SunriseFloatingPopupDamageSlash
                  accentColor: "#EF6B73"
                  glyph: Slash
                """, overwrite: true, changed: changed);
            pair.Server.ProtoMan.ReloadPrototypes(changed);
        });
        await pair.Server.WaitAssertion(() =>
        {
            var styles = pair.Server.System<SunriseFloatingPopupStyleSystem>();
            Assert.That(styles.GetDamageStyle("Slash").ID, Is.EqualTo("SunriseFloatingPopupDamageBlunt"));
            Assert.That(styles.GetDamageStyle("Blunt").ID, Is.EqualTo(SunriseFloatingPopupStyleSystem.FallbackStyle.Id));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DuplicateDamageStylesDoNotPartiallyReplaceIndex()
    {
        await using var pair = await PoolManager.GetServerClient();
        Exception? error = null;
        var styles = pair.Server.System<SunriseFloatingPopupStyleSystem>();
        ProtoId<SunriseFloatingPopupStylePrototype> slashStyle = "SunriseFloatingPopupDamageSlash";
        var slash = pair.Server.ProtoMan.Index(slashStyle);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                slash.DamageType = "Blunt";
                try
                {
                    RaiseStyleReload(pair.Server.EntMan);
                }
                catch (InvalidOperationException exception)
                {
                    error = exception;
                }
            });
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(error, Is.Not.Null, "Дубли типа урона должны отвергаться.");
                Assert.That(styles.GetDamageStyle("Blunt").ID, Is.EqualTo("SunriseFloatingPopupDamageBlunt"));
                Assert.That(styles.GetDamageStyle("Slash").ID, Is.EqualTo("SunriseFloatingPopupDamageSlash"));
            });
        }
        finally
        {
            await pair.Server.WaitPost(() =>
            {
                slash.DamageType = "Slash";
                RaiseStyleReload(pair.Server.EntMan);
            });
        }
        await pair.CleanReturnAsync();
    }

    private static void RaiseStyleReload(IEntityManager entities)
    {
        var changed = new PrototypesReloadedEventArgs(
            [typeof(SunriseFloatingPopupStylePrototype)],
            new Dictionary<Type, PrototypesReloadedEventArgs.PrototypeChangeSet>());
        entities.EventBus.RaiseEvent(EventSource.Local, changed);
    }

    private static SunriseFloatingPopupEntry[] TestEntries() =>
    [
        new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
        new("SunriseFloatingPopupDamageSlash", FixedPoint2.New(-3.25), "Slash"),
        new("SunriseFloatingPopupHealing", FixedPoint2.New(2.5)),
    ];

    private static async Task<List<SunriseFloatingPopupEvent>> ReadFinalizedReplay(
        ReplayRecordingFinished recording, IRobustSerializer serializer)
    {
        // WaitWriteTasks завершается перед finally с ZipArchive.Dispose в потоке записи движка.
        // Ждём фактически читаемый архив, отдавая потоку возможность дописать центральный каталог ZIP.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return ReadRecordedPopups(recording, serializer);
            }
            catch (InvalidDataException) when (attempt < 100)
            {
                await Task.Delay(10);
            }
        }
    }

    private static List<SunriseFloatingPopupEvent> ReadRecordedPopups(
        ReplayRecordingFinished recording, IRobustSerializer serializer)
    {
        // У тестового VirtualFileStream свойство Length зависит от текущей позиции.
        // ZIP требует стабильной длины при произвольных переходах, поэтому читаем снимок обычного MemoryStream.
        using var input = recording.Directory.OpenRead(recording.Path);
        using var snapshot = new MemoryStream();
        input.CopyTo(snapshot);
        snapshot.Position = 0;
        using var archive = new ZipArchive(snapshot, ZipArchiveMode.Read);
        var result = new List<SunriseFloatingPopupEvent>();
        foreach (var file in archive.Entries)
        {
            if (!file.Name.StartsWith(ReplayConstants.DataFilePrefix, StringComparison.Ordinal))
                continue;
            using var stream = file.Open();
            var sizeBuffer = new byte[4];
            stream.ReadExactly(sizeBuffer);
            using var decompressor = new ZStdDecompressStream(stream, false);
            using var data = new MemoryStream(BitConverter.ToInt32(sizeBuffer));
            decompressor.CopyTo(data);
            data.Position = 0;
            while (data.Position < data.Length)
            {
                serializer.DeserializeDirect(data, out GameState _);
                serializer.DeserializeDirect(data, out ReplayMessage messages);
                result.AddRange(messages.Messages.OfType<SunriseFloatingPopupEvent>());
            }
        }
        return result;
    }
}
