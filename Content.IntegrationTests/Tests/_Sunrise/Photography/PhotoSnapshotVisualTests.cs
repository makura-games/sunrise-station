using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Client._Sunrise.Photography;
using Content.Server._Sunrise.Photography;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Storage.Components;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;
using static Content.Shared.Paper.PaperComponent;

namespace Content.IntegrationTests.Tests._Sunrise.Photography;

[TestFixture]
public sealed class PhotoSnapshotVisualTests
{
    private sealed class ObserverOverlay : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities | OverlaySpace.WorldSpaceBelowFOV;
        protected override void Draw(in OverlayDrawArgs args) { }
    }

    [Test]
    public async Task IsolateObserverOverlaysAndRestoreOnFailure()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.Client.WaitAssertion(() =>
        {
            var overlays = pair.Client.Resolve<IOverlayManager>();
            var replay = pair.Client.System<PhotoReplaySystem>();
            var observer = new ObserverOverlay();
            overlays.AddOverlay(observer);
            try
            {
                var before = overlays.AllOverlays.ToArray();
                var decals = overlays.HasOverlay<Content.Client.Decals.Overlays.DecalOverlay>();
                Assert.Throws<InvalidOperationException>(() => replay.RenderFrame(() =>
                {
                    Assert.That(overlays.HasOverlay<ObserverOverlay>(), Is.False);
                    Assert.That(overlays.HasOverlay<Content.Client.Decals.Overlays.DecalOverlay>(), Is.EqualTo(decals));
                    throw new InvalidOperationException();
                }));
                Assert.That(overlays.AllOverlays, Is.EquivalentTo(before));
                Assert.That(overlays.GetOverlay<ObserverOverlay>(), Is.SameAs(observer));
            }
            finally
            {
                overlays.RemoveOverlay(observer);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FreezeVisualLayersAndRejectUnrelatedData()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        using var buffer = new MemoryStream();
        await pair.Server.WaitAssertion(() =>
        {
            var builder = pair.Server.System<PhotoSceneBuilder>();
            var damage = new DamageSpecifier();
            damage.DamageDict["Blunt"] = 17;
            damage.DamageDict["Poison"] = 6;
            var wounds = builder.CaptureDamageVisuals("MobHuman", damage);
            Assert.That(wounds?.GetTotal(), Is.EqualTo(Content.Shared.FixedPoint.FixedPoint2.New(10)));
            Assert.That(builder.CaptureDamageVisuals("Paper", damage), Is.Null);

            var pipes = new Dictionary<string, string> { ["lower"] = "straight" };
            var layers = new List<string> { "full" };
            var state = PhotoSceneBuilder.CaptureAppearance(new AppearanceComponentState(new()
            {
                [PaperVisuals.Stamp] = "stamp",
                [DisguiseVisuals.PrototypeId] = "Chair",
                [AtmosPipeLayerVisuals.SpriteLayers] = pipes,
                [StorageMapVisuals.LayerChanged] = new ShowLayerData(layers),
                [PaperVisuals.Status] = "private text",
                [StorageMapVisuals.InitLayers] = new NetEntity(123),
            }));
            layers.Clear();
            pipes.Clear();
            pair.Server.Resolve<IRobustSerializer>().SerializeDirect(buffer, state);
        });
        await pair.Client.WaitAssertion(() =>
        {
            buffer.Position = 0;
            pair.Client.Resolve<IRobustSerializer>().DeserializeDirect(buffer, out AppearanceComponentState state);
            Assert.That(state.Data.Count, Is.EqualTo(4));
            Assert.That(state.Data[PaperVisuals.Stamp], Is.EqualTo("stamp"));
            Assert.That(state.Data[DisguiseVisuals.PrototypeId], Is.EqualTo("Chair"));
            Assert.That(((ShowLayerData) state.Data[StorageMapVisuals.LayerChanged]).QueuedEntities.Single(), Is.EqualTo("full"));
            Assert.That(((Dictionary<string, string>) state.Data[AtmosPipeLayerVisuals.SpriteLayers])["lower"], Is.EqualTo("straight"));
        });
        await pair.CleanReturnAsync();
    }
}
