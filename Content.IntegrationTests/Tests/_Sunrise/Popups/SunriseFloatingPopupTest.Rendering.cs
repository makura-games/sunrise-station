#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Robust.Client.Replays.Playback;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ClientOverlay = Content.Client._Sunrise.Popups.SunriseFloatingPopupOverlay;
using ClientPopups = Content.Client._Sunrise.Popups.SunriseFloatingPopupSystem;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupTest
{
    [Test]
    public async Task FontScaleStaysFixedDuringAppearance()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<ClientOverlay>();
        var fontField = typeof(ClientOverlay).GetField("_font", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var draw = typeof(ClientOverlay).GetMethod("DrawGroup", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var font = new RecordingFont();
        RecordingDrawingHandle handle = default!;
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
            handle = new RecordingDrawingHandle();
            var original = fontField.GetValue(overlay);
            try
            {
                // Проверяем реальные запросы renderer к шрифту без зависимости от GPU и без тестового API в игре.
                fontField.SetValue(overlay, font);
                for (var i = 0; i < 10; i++)
                {
                    popups.FrameUpdate(0.007f + i * 0.00031f);
                    draw.Invoke(overlay, [handle, popups.Groups[0], new Vector2(100, 300), 1.5f]);
                }
            }
            finally
            {
                fontField.SetValue(overlay, original);
            }
        });
        Assert.That(font.Scales,
            Is.EquivalentTo(new[] { 1.5f }),
            "Анимация не должна создавать новый атлас шрифта для каждого кадра.");
        Assert.That(handle.Transforms.Any(matrix => matrix.M11 != 1), Is.True);
        Assert.That(handle.GetTransform(), Is.EqualTo(Matrix3x2.Identity));
        Assert.That(handle.Primitives, Is.GreaterThan(0));
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
            handle.Dispose();
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(nameof(IReplayPlaybackManager.ReplayCheckpointReset))]
    [TestCase(nameof(IReplayPlaybackManager.BeforeSetTick))]
    [TestCase(nameof(IReplayPlaybackManager.AfterSetTick))]
    [TestCase(nameof(IReplayPlaybackManager.ReplayPlaybackStopped))]
    public async Task ReplaySeekClearsTransientGroups(string signalName)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        var playback = client.ResolveDependency<IReplayPlaybackManager>();
        var signal = playback.GetType()
            .GetField(signalName,
                BindingFlags.Instance | BindingFlags.NonPublic)!;
        var callbacks = ((Action?)signal.GetValue(playback))?.GetInvocationList()
            .Where(callback => ReferenceEquals(callback.Target, popups))
            .Cast<Action>()
            .ToArray() ?? [];
        Assert.That(callbacks,
            Has.Length.EqualTo(1),
            "Плашки должны очищаться при возврате реплея к контрольной точке.");
        // Вызываем только подписчика плашек: остальным системам для этого события нужен загруженный реплей.
        await client.WaitPost(() => callbacks[0]());
        await client.WaitAssertion(() => Assert.That(popups.Groups, Is.Empty));
        await client.WaitPost(() => client.EntMan.DeleteEntity(source));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClientPopupAssemblyPassesSandboxVerification()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.CheckSandboxed(typeof(ClientPopups).Assembly);
        await pair.CleanReturnAsync();
    }

    private sealed class RecordingFont : Font
    {
        public readonly HashSet<float> Scales = new();

        private int Metric(float scale, int value)
        {
            Scales.Add(scale);
            return (int)(value * scale);
        }

        public override int GetAscent(float scale) => Metric(scale, 12);
        public override int GetHeight(float scale) => Metric(scale, 16);
        public override int GetDescent(float scale) => Metric(scale, 4);
        public override int GetLineHeight(float scale) => Metric(scale, 18);

        public override float DrawChar(DrawingHandleBase handle,
            Rune rune,
            Vector2 baseline,
            float scale,
            Color color,
            bool fallback = true) => Metric(scale, 8);

        public override float DrawCharOutline(DrawingHandleBase handle,
            Rune rune,
            Vector2 baseline,
            float scale,
            TextOutline outline,
            bool fallback = true) => Metric(scale, 8);

        public override CharMetrics? GetCharMetrics(Rune rune, float scale, bool fallback = true) =>
            new(0, 12, Metric(scale, 8), 8, 16);
    }

    private sealed class RecordingDrawingHandle() : DrawingHandleScreen(Texture.White)
    {
        public readonly List<Matrix3x2> Transforms = new();
        public int Primitives;
        private Matrix3x2 _matrix = Matrix3x2.Identity;
        private ShaderInstance? _shader;

        public override void SetTransform(in Matrix3x2 matrix)
        {
            _matrix = matrix;
            Transforms.Add(matrix);
        }

        public override Matrix3x2 GetTransform() => _matrix;
        public override void UseShader(ShaderInstance? shader) => _shader = shader;
        public override ShaderInstance? GetShader() => _shader;

        public override void DrawPrimitives(DrawPrimitiveTopology topology,
            Texture texture,
            ReadOnlySpan<DrawVertexUV2DColor> vertices) => Primitives++;

        public override void DrawPrimitives(DrawPrimitiveTopology topology,
            Texture texture,
            ReadOnlySpan<ushort> indices,
            ReadOnlySpan<DrawVertexUV2DColor> vertices) => Primitives++;

        public override void DrawRect(UIBox2 rect, Color color, bool filled = true) => Primitives++;

        public override void DrawTextureRectRegion(Texture texture,
            UIBox2 rect,
            UIBox2? subRegion = null,
            Color? modulate = null) => Primitives++;

        public override void DrawLine(Vector2 from, Vector2 to, Color color) => Primitives++;

        public override void DrawEntity(EntityUid entity,
            Vector2 position,
            Vector2 scale,
            Angle? worldRot,
            Angle eyeRotation = default,
            Direction? overrideDirection = null,
            SpriteComponent? sprite = null,
            TransformComponent? xform = null,
            SharedTransformSystem? xformSystem = null) => Primitives++;

        public override void RenderInRenderTarget(IRenderTarget target, Action action, Color? clearColor) => action();
    }
}
