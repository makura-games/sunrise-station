using Content.Server._Sunrise.ClockworkCult;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Antag;

[TestFixture]
public sealed class ClownAntagTest
{
    private static readonly EntProtoId Clumsy = "StatusEffectClumsyClown";
    private static readonly EntProtoId Cult = "MindRoleClockworkCultist";
    private static readonly EntProtoId Traitor = "MindRoleTraitor";

    [Test]
    public async Task ClownSuppressesClumsinessWhileMindHasAnyAntagRole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var roles = server.System<SharedRoleSystem>();
        var minds = server.System<SharedMindSystem>();
        var effects = server.System<StatusEffectsSystem>();
        EntityUid clown = default, mind = default, human = default;
        var initialApplied = false;

        await server.WaitPost(() =>
        {
            clown = em.SpawnEntity("MobHuman", map.GridCoords);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<PermanentStatusEffectsComponent>(clown).StatusEffects.Add(Clumsy);
            initialApplied = effects.TrySetStatusEffectDuration(clown, Clumsy);
            mind = minds.CreateMind(null, "Клоун").Owner;
            minds.TransferTo(mind, clown);
            roles.MindAddRole(mind, Traitor, silent: true);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(initialApplied, Is.True);
            Assert.That(effects.HasStatusEffect(clown, Clumsy), Is.False);
        });

        await server.WaitPost(() =>
        {
            roles.MindAddRole(mind, Cult, silent: true);
            roles.MindRemoveRole<TraitorRoleComponent>(mind);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() => Assert.That(effects.HasStatusEffect(clown, Clumsy), Is.False));

        await server.WaitPost(() => minds.TransferTo(mind, human));
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(effects.HasStatusEffect(clown, Clumsy), Is.True);
            Assert.That(effects.HasStatusEffect(human, Clumsy), Is.False);
        });

        await server.WaitPost(() => minds.TransferTo(mind, clown));
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() => Assert.That(effects.HasStatusEffect(clown, Clumsy), Is.False));

        await server.WaitPost(() => roles.MindRemoveRole<ClockworkCultistRoleComponent>(mind));
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() => Assert.That(effects.HasStatusEffect(clown, Clumsy), Is.True));

        await pair.CleanReturnAsync();
    }
}
