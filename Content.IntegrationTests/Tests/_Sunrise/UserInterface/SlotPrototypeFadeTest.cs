using System.Linq;
using Content.Client.UserInterface;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.UserInterface;

public sealed class SlotPrototypeFadeTest : GameTest
{
    [Test]
    public async Task EmptyHandPreviewKeepsFadeAcrossTreeChanges()
    {
        await Client.WaitAssertion(() =>
        {
            var root = Client.ResolveDependency<IUserInterfaceManager>().StateRoot;
            var slot = new HandButton("test", HandLocation.Functional);
            var view = slot.Children.OfType<EntityPrototypeView>().Single();
            var item = CEntMan.SpawnEntity("CableApcStack10", MapCoordinates.Nullspace);
            var faded = Color.DarkGray.WithAlpha(0.65f);
            try
            {
                slot.SetPrototype("CableApcStack10", true);
                Assert.That(view.Entity, Is.Null);
                root.AddChild(slot);
                Assert.That(view.Entity, Is.Not.Null);
                Assert.That(view.Modulate, Is.EqualTo(faded));

                root.RemoveChild(slot);
                root.AddChild(slot);
                Assert.That(view.Entity, Is.Not.Null);
                Assert.That(view.Modulate, Is.EqualTo(faded));

                slot.SetPrototype("CableApcStack10", false);
                Assert.That(view.Modulate, Is.EqualTo(Color.White));
                slot.SetPrototype("CableMVStack10", true);
                Assert.That(view.Modulate, Is.EqualTo(faded));
                slot.SetEntity(item);
                Assert.That(slot.Entity, Is.EqualTo(item));
                Assert.That(((IEntityControl) slot).UiEntity, Is.EqualTo(item));
                Assert.That(view.Visible, Is.False);

                slot.SetPrototype("CableApcStack10", true);
                Assert.That(slot.Entity, Is.Null);
                Assert.That(((IEntityControl) slot).UiEntity, Is.Null);
                Assert.That(view.Visible, Is.True);
                Assert.That(view.Modulate, Is.EqualTo(faded));
                Assert.That(CEntMan.EntityExists(item), Is.True);

                slot.SetEntity(null);
                Assert.That(view.Visible, Is.False);
            }
            finally
            {
                slot.Orphan();
                CEntMan.DeleteEntity(item);
            }
        });
    }
}
