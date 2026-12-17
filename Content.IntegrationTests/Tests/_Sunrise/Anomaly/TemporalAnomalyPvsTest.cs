using System;
using System.Numerics;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Anomaly;

[TestFixture]
public sealed class TemporalAnomalyPvsTest
{
    [Test]
    public async Task WideFieldFollowsSubscribedEyeAndIsReacquiredAtItsEdge()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var entities = server.EntMan;
        var dilation = server.System<SharedTimeDilationSystem>();
        var clientDilation = client.System<SharedTimeDilationSystem>();
        var transform = server.System<SharedTransformSystem>();
        var subscribers = server.System<SharedViewSubscriberSystem>();
        var visibility = server.System<SharedVisibilitySystem>();
        var station = await pair.CreateTestMap();
        var remote = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        var originalPvs = server.CfgMan.GetCVar(CVars.NetPVS);
        var originalBudget = client.CfgMan.GetCVar(CVars.NetPVSEntityBudget);
        EntityUid observer = default, camera = default, field = default;
        NetEntity netField = default;
        const ushort hiddenLayer = 1 << 8;

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, true);
                observer = entities.SpawnEntity(null, remote.GridCoords);
                camera = entities.SpawnEntity(null, station.GridCoords.Offset(Vector2.UnitX * 103f));
                var cameraEye = entities.AddComponent<EyeComponent>(camera);
                var eyes = server.System<SharedEyeSystem>();
                eyes.SetPvsScale((camera, cameraEye), 2f);
                eyes.SetOffset(camera, Vector2.UnitX * -18f, cameraEye);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
                field = entities.SpawnEntity("SunriseTemporalAnomalyAftermath", station.GridCoords);
                var comp = entities.GetComponent<TimeDilationFieldComponent>(field);
                comp.ExpansionSpeed = 0f;
                dilation.SetFieldRadius((field, comp), 50f);
                netField = entities.GetNetEntity(field);
            });
            await pair.RunTicksSync(12);
            await client.WaitAssertion(() => Assert.That(IsPresent(), Is.False));

            await client.WaitPost(() => client.CfgMan.SetCVar(CVars.NetPVSEntityBudget, 0));
            await pair.RunTicksSync(8);
            await server.WaitPost(() => subscribers.AddViewSubscriber(camera, pair.Player));
            await pair.RunTicksSync(12);
            await client.WaitAssertion(() =>
                Assert.That(IsPresent(), Is.False, "Поле учитывает уменьшенный лимит сущностей PVS."));

            await server.WaitPost(() => visibility.AddLayer(field, hiddenLayer));
            await client.WaitPost(() => client.CfgMan.SetCVar(CVars.NetPVSEntityBudget, originalBudget));
            await pair.RunTicksSync(12);
            await client.WaitAssertion(() =>
                Assert.That(IsPresent(), Is.False, "Поле учитывает маску видимости камеры."));

            await server.WaitPost(() => visibility.RemoveLayer(field, hiddenLayer));
            await pair.RunTicksSync(12);
            await client.WaitAssertion(CheckReceived);

            await server.WaitPost(() =>
            {
                server.System<SharedEyeSystem>().SetPvsScale(camera, 1f);
                var contentEye = entities.AddComponent<ContentEyeComponent>(camera);
                server.System<SharedContentEyeSystem>().SetZoom(camera, new Vector2(2f), ignoreLimits: true, eye: contentEye);
            });
            await pair.RunTicksSync(12);
            await client.WaitAssertion(CheckReceived);

            await server.WaitPost(() => subscribers.RemoveViewSubscriber(camera, pair.Player));
            await pair.RunTicksSync(12);
            await client.WaitAssertion(() => Assert.That(IsPresent(), Is.False));

            await server.WaitPost(() => transform.SetCoordinates(observer, station.GridCoords.Offset(Vector2.UnitX * 49f)));
            await pair.RunTicksSync(12);
            await client.WaitAssertion(CheckReceived);

            await server.WaitPost(() => dilation.SetFieldRadius(field, 3f));
            await pair.RunTicksSync(12);
            await client.WaitAssertion(() => Assert.That(IsPresent(), Is.False));
        }
        finally
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(CVars.NetPVSEntityBudget, originalBudget));
            await server.WaitPost(() =>
            {
                subscribers.RemoveViewSubscriber(camera, pair.Player);
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && entities.EntityExists(uid) ? uid : null);
                server.CfgMan.SetCVar(CVars.NetPVS, originalPvs);
            });
        }

        await pair.CleanReturnAsync();

        bool IsPresent() => client.EntMan.TryGetEntity(netField, out var uid) &&
                            (client.EntMan.GetComponent<MetaDataComponent>(uid.Value).Flags & MetaDataFlags.Detached) == 0;

        void CheckReceived()
        {
            Assert.That(IsPresent(), Is.True, "Поле пересекает область обзора, даже если центр вне PVS.");
            var uid = client.EntMan.GetEntity(netField);
            var comp = client.EntMan.GetComponent<TimeDilationFieldComponent>(uid);
            Assert.That(comp.Shader, Is.EqualTo("SunriseTemporalAnomalyAftermath"));
            Assert.That(clientDilation.GetFieldRadius((uid, comp)), Is.EqualTo(50f));
        }
    }

    [Test]
    public async Task LateConnectionReceivesTheCurrentExpansion()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var (server, client) = pair;
        var entities = server.EntMan;
        var fields = server.System<SharedTimeDilationSystem>();
        var maps = server.System<SharedMapSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var originalPvs = server.CfgMan.GetCVar(CVars.NetPVS);
        EntityUid field = default, observer = default;
        NetEntity netField = default;
        TimeSpan sample = default;
        var radius = 0f;

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, true);
                var map = maps.CreateMap(out _);
                var center = new EntityCoordinates(map, Vector2.Zero);
                field = entities.SpawnAttachedTo("SunriseTemporalAnomalyAftermath", center);
                fields.SetFieldRadius(field, 50f);
                observer = entities.SpawnAttachedTo(null, center.Offset(40f * Vector2.UnitX));
                netField = entities.GetNetEntity(field);
            });
            await pair.RunSeconds(11.5f);
            await pair.Connect();
            var clientFields = client.System<SharedTimeDilationSystem>();
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, observer));
            await pair.RunTicksSync(14);

            await server.WaitPost(() =>
            {
                sample = timing.CurTime;
                radius = fields.GetFieldRadius((field, entities.GetComponent<TimeDilationFieldComponent>(field)), sample);
            });
            await server.WaitAssertion(() => Assert.That(radius, Is.InRange(35f, 49f)));

            await client.WaitAssertion(() =>
            {
                Assert.That(client.EntMan.TryGetEntity(netField, out var uid), Is.True);
                var comp = client.EntMan.GetComponent<TimeDilationFieldComponent>(uid!.Value);
                Assert.That(comp.Shader, Is.EqualTo("SunriseTemporalAnomalyAftermath"));
                Assert.That(clientFields.GetFieldRadius((uid.Value, comp), sample), Is.EqualTo(radius).Within(0.001f));
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, originalPvs));
        }

        await pair.CleanReturnAsync();
    }
}
