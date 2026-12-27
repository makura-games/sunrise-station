using System.Linq;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
                slot.SetEntity(null);
                Assert.That(view.Visible, Is.False);
            }
            finally
            {
                slot.Orphan();
            }
        });
    }
}
