using System;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.DoAfter;
using Content.Shared.Medical;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationDoAfterTest
{
    [Test]
    public async Task DoAfterKeepsProgressWhenTimeSlowsStopsAndResumes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var doAfters = server.System<SharedDoAfterSystem>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var map = await pair.CreateTestMap();
        var completedEvent = new HealingDoAfterEvent();
        var delay = TimeSpan.FromSeconds(4);
        EntityUid performer = default, source = default;
        DoAfterId? action = null;
        float progress = 0f, frozenProgress = 0f;
        var started = false;

        await server.WaitPost(() =>
        {
            performer = entities.SpawnEntity(null, map.GridCoords);
            source = entities.SpawnEntity(null, map.GridCoords);
            entities.AddComponent<DoAfterComponent>(performer);

            var args = new DoAfterArgs(entities, performer, delay, completedEvent, performer)
            {
                RequireCanInteract = false,
            };
            started = doAfters.TryStartDoAfter(args, out action);
        });
        await server.WaitAssertion(() => Assert.That(started, Is.True));

        await pair.RunSeconds(0.6f);
        await server.WaitAssertion(() =>
        {
            progress = SharedDoAfterSystem.GetProgress(completedEvent.DoAfter, timing.CurTime);
            Assert.That(progress, Is.EqualTo(0.15f).Within(0.02f));
        });

        await server.WaitPost(() =>
            dilation.Apply(performer, source, timing.CurTime + TimeSpan.FromSeconds(10), new(1f, 1f, 1f, 0.25f)));
        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() =>
        {
            var slowedProgress = SharedDoAfterSystem.GetProgress(completedEvent.DoAfter, timing.CurTime);
            Assert.That(slowedProgress - progress, Is.EqualTo(0.05f).Within(0.02f));
        });

        await server.WaitPost(() =>
            dilation.Apply(performer, source, timing.CurTime + TimeSpan.FromSeconds(10), new(1f, 1f, 1f, 0f)));
        await pair.RunSeconds(0.15f);
        await server.WaitPost(() => frozenProgress = SharedDoAfterSystem.GetProgress(completedEvent.DoAfter, timing.CurTime));

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(doAfters.GetStatus(action), Is.EqualTo(DoAfterStatus.Running));
                Assert.That(SharedDoAfterSystem.GetProgress(completedEvent.DoAfter, timing.CurTime), Is.EqualTo(frozenProgress));
            });
        });

        await server.WaitPost(() => dilation.RemoveSource(performer, source));
        await pair.RunSeconds(0.6f);
        await server.WaitAssertion(() =>
        {
            progress = SharedDoAfterSystem.GetProgress(completedEvent.DoAfter, timing.CurTime);
            Assert.That(progress - frozenProgress, Is.EqualTo(0.15f).Within(0.02f));
        });

        await pair.RunSeconds((float) delay.TotalSeconds * (1f - progress) + 0.1f);
        await server.WaitAssertion(() => Assert.That(doAfters.GetStatus(action), Is.EqualTo(DoAfterStatus.Finished)));
        await pair.CleanReturnAsync();
    }
}
