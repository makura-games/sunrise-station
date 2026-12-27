#nullable enable

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Pinpointer;
using Content.Server.Verbs;
using Content.Shared.Pinpointer;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.Pinpointer;

public sealed class PinpointerSwitchTargetTest : GameTest
{
    [Test]
    public async Task SwitchTargetRequiresActiveComponentSearch()
    {
        await Server.WaitAssertion(() =>
        {
            var verbs = SEntMan.System<VerbSystem>();
            var pointers = SEntMan.System<PinpointerSystem>();
            var user = SSpawn("MobHuman");
            var universal = SSpawn("PinpointerUniversal");
            var nuclear = SSpawn("PinpointerNuclear");
            var text = Loc.GetString("pinpointer-switch-target");

            Verb? SwitchVerb(EntityUid uid) => verbs.GetLocalVerbs(uid, user, typeof(AlternativeVerb), force: true)
                .SingleOrDefault(verb => verb.Text == text);

            pointers.SetActive(universal, true);
            Assert.That(SwitchVerb(universal), Is.Null);
            Assert.That(SwitchVerb(nuclear), Is.Null);

            var first = SSpawn("NukeDisk");
            var second = SSpawn("NukeDisk");
            pointers.SetActive(nuclear, true);
            pointers.SetTarget(nuclear, first);
            var verb = SwitchVerb(nuclear);
            Assert.That(verb, Is.Not.Null);
            verb!.Act!();
            Assert.That(SComp<PinpointerComponent>(nuclear).Target, Is.EqualTo(second));

            pointers.SetActive(nuclear, false);
            verb.Act!();
            Assert.That(SComp<PinpointerComponent>(nuclear).Target, Is.EqualTo(second));
        });
    }
}
