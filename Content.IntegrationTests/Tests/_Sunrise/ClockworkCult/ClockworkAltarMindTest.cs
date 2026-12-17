using System.Linq;
using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Shared.Damage;
using Content.Shared.Ghost.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mindshield.Components;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Buckle;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkAltarMindTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    [Test]
    public async Task RitualInterruptionAndMindTransfer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var buckle = server.System<SharedBuckleSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var altars = server.System<ClockworkAltarSystem>();
        var damage = server.System<DamageableSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default, first = default, second = default, altar = default, mind = default;
        EntityUid ruleEntity = default;
        ClockworkAltarComponent ritual = default!;
        ClockworkCultRuleComponent rule = default!;
        var initialPower = 0;

        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            // В этом тесте измеряем начисление до отдельного списания за цель Сердца.
            rule.NeedHeartPowerCostRatio = 0;
            initialPower = rule.ClockworkPower;
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(cultists.TryConvertCultist(user, giveConversionItem: false, rule: rule), Is.True);
            altar = em.SpawnEntity("SunriseAltarCredence", map.GridCoords);
            ritual = em.GetComponent<ClockworkAltarComponent>(altar);
            first = em.SpawnEntity("MobHuman", map.GridCoords);
            em.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(first);
            second = em.SpawnEntity("MobHuman", map.GridCoords);
            em.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(second);
            mind = minds.CreateMind(null, "Ritual").Owner;
            minds.TransferTo(mind, first);
            var settings = em.GetComponent<ClockworkAltarComponent>(altar);
            Assert.That(altars.CanRitualTarget(settings, first), Is.True);
            Assert.That(altars.CanRitualTarget(settings, second), Is.False);
            var xeno = em.SpawnEntity("MobHumanoidXeno", map.GridCoords);
            minds.TransferTo(minds.CreateMind(null, "Xeno"), xeno);
            Assert.That(altars.CanRitualTarget(settings, xeno), Is.False);
            em.EnsureComponent<MindShieldComponent>(first);
            Assert.That(buckle.TryBuckle(first, user, altar), Is.True);
        });

        async Task Tick()
        {
            await server.WaitPost(() => ritual.NextSecond = TimeSpan.Zero);
            await pair.RunTicksSync(1);
        }

        for (var i = 0; i < 9; i++)
        {
            await Tick();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(ritual.RitualSeconds, Is.EqualTo(9));
            Assert.That(ritual.ExtractingSoul, Is.True);
            Assert.That(damage.GetPositiveDamage((first, em.GetComponent<DamageableComponent>(first))).AnyPositive(), Is.False);
            em.RemoveComponent<MindShieldComponent>(first);
        });
        for (var i = 0; i < 7; i++)
        {
            await Tick();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(ritual.RitualSeconds, Is.EqualTo(16));
            Assert.That(cultists.IsCultist(first), Is.False);
            var injuries = damage.GetPositiveDamage((first, em.GetComponent<DamageableComponent>(first))).DamageDict;
            Assert.That(injuries["Blunt"].Float(), Is.EqualTo(35));
            Assert.That(injuries["Heat"].Float(), Is.EqualTo(35));
            Assert.That(buckle.TryUnbuckle(first, user), Is.True);
            Assert.That(ritual.RitualSeconds, Is.Zero);
            Assert.That(ritual.ExtractingSoul, Is.False);
            Assert.That(ritual.RitualVictim, Is.Null);
            minds.TransferTo(mind, second);
            Assert.That(buckle.TryBuckle(second, user, altar), Is.True);
        });
        await Tick();
        await server.WaitAssertion(() =>
        {
            Assert.That(ritual.RitualVictim, Is.EqualTo(second));
            Assert.That(ritual.RitualSeconds, Is.EqualTo(1));
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower));
            damage.ChangeDamage(second, new DamageSpecifier
            {
                DamageDict = { ["Slash"] = 30, ["Piercing"] = 30, ["Shock"] = 30, ["Cold"] = 32 },
            }, ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true);
            ritual.RitualSeconds = 8;
        });
        await Tick();
        await server.WaitAssertion(() =>
        {
            Assert.That(cultists.IsCultist(second), Is.True);
            var after = damage.GetPositiveDamage((second, em.GetComponent<DamageableComponent>(second))).DamageDict;
            Assert.That(after["Piercing"].Float(), Is.EqualTo(10));
            Assert.That(after["Cold"].Float(), Is.EqualTo(12));
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 200));
            Assert.That(cultists.TryDeconvertCultist(second), Is.True);
            minds.TransferTo(mind, first);
            Assert.That(buckle.TryBuckle(first, user, altar), Is.True);
            ritual.RitualVictim = first;
            ritual.RitualSeconds = 8;
        });
        await Tick();
        await server.WaitAssertion(() =>
        {
            Assert.That(cultists.IsCultist(first), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 200));
            Assert.That(damage.GetPositiveDamage((first, em.GetComponent<DamageableComponent>(first))).AnyPositive(), Is.False);
            Assert.That(server.System<StatusEffectsSystem>().TryGetStatusEffect(first, "StatusEffectBlindness", out _), Is.True);
            em.DeleteEntity(ruleEntity);
            em.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("never", false)]
    [TestCase("never", true)]
    [TestCase("owned", false)]
    [TestCase("visiting", false)]
    [TestCase("visiting", true)]
    [TestCase("departed", true)]
    [TestCase("departed", false)]
    [TestCase("banned", false)]
    [TestCase("banned", true)]
    public async Task AltarRequiresMindHistoryButAllowsGhosts(string state, bool extract)
    {
        var banned = state == "banned";
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = banned,
            Destructive = banned,
            Fresh = banned,
        });
        var server = pair.Server;
        var entities = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var map = await pair.CreateTestMap();
        EntityUid victim = default, altar = default, ruleEntity = default;
        ClockworkCultRuleComponent rule = default!;
        var initialPower = 0;

        EntityUid victimMind = default, brain = default;
        if (banned)
        {
            await server.WaitAssertion(() =>
            {
                var info = new CreateRoleBanInfo("Clockwork altar test").AddAntag("ClockworkCultist");
                info.AddUser(pair.Player!.UserId, pair.Player.Name);
                server.ResolveDependency<IBanManager>().CreateRoleBan(info);
            });
            await pair.RunSeconds(1);
        }

        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            rule = entities.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            var cultist = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            Assert.That(cultists.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            altar = entities.SpawnEntity("SunriseAltarCredence", map.GridCoords);
            victim = entities.SpawnEntity("MobHuman", map.GridCoords);
            if (state != "never")
            {
                var (mind, component) = minds.CreateMind(banned ? pair.Player!.UserId : null, "Altar test");
                victimMind = mind;
                if (banned)
                {
                    brain = server.System<Content.Shared.Body.BodySystem>()
                        .EnumerateOrgans<Content.Shared.Body.Components.BrainComponent>(victim).Single().Owner;
                }
                minds.TransferTo(mind, victim);
                if (state == "visiting")
                {
                    var ghost = entities.SpawnEntity("MobObserver", map.GridCoords);
                    minds.Visit(mind, ghost, component);
                    Assert.That(component.VisitingEntity, Is.EqualTo(ghost));
                    Assert.That(minds.TryGetMind(victim, out _, out _), Is.True);
                }
                else if (state == "departed")
                {
                    var ghost = entities.SpawnEntity("MobObserver", map.GridCoords);
                    minds.TransferTo(mind, ghost);
                    Assert.That(minds.TryGetMind(victim, out _, out _), Is.False);
                    Assert.That(entities.GetComponent<MindContainerComponent>(victim).LastMindStored, Is.EqualTo(mind));
                }
            }

            if (extract)
                entities.EnsureComponent<MindShieldComponent>(victim);

            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(victim, cultist, altar), Is.True);
            var ritual = entities.GetComponent<ClockworkAltarComponent>(altar);
            ritual.RitualVictim = victim;
            ritual.ExtractingSoul = extract;
            ritual.RitualSeconds = (extract ? ritual.SoulExtractThresholdSeconds : ritual.ConvertThresholdSeconds) - 1;
            ritual.NextSecond = TimeSpan.Zero;
            // В этом тесте измеряем начисление до отдельного списания за цель Сердца.
            rule.NeedHeartPowerCostRatio = 0;
            initialPower = rule.ClockworkPower;
        });
        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            if (state == "never")
            {
                Assert.That(entities.Deleted(victim), Is.False);
                Assert.That(cultists.IsCultist(victim), Is.False);
                Assert.That(entities.GetComponent<ClockworkAltarComponent>(altar).RitualSeconds, Is.Zero);
                Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower));
            }
            else if (banned)
            {
                Assert.That(entities.Deleted(victim), Is.True);
                Assert.That(entities.Deleted(brain), Is.False);
                Assert.That(minds.TryGetMind(brain, out _, out _), Is.False);
                var observer = entities.GetComponent<MindComponent>(victimMind).OwnedEntity;
                Assert.That(entities.HasComponent<GhostComponent>(observer), Is.True);
                var vessel = server.System<Content.Server.Ghost.Roles.GhostRoleSystem>().GhostRoles.Single(
                    role => entities.HasComponent<ClockworkSoulVesselComponent>(role.Owner)).Owner;
                Assert.That(minds.TryGetMind(vessel, out _, out _), Is.False);
                Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 600));
                Assert.That(entities.GetComponent<ClockworkAltarComponent>(altar).RitualSeconds, Is.Zero);
            }
            else if (extract)
            {
                Assert.That(entities.Deleted(victim), Is.True);
                // У тестового разума нет подключённого игрока. Розыгрыш не приносит 200 за обращение.
                Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 600));
                Assert.That(server.System<Content.Server.Ghost.Roles.GhostRoleSystem>().GhostRoles.Any(
                    role => entities.HasComponent<ClockworkSoulVesselComponent>(role.Owner)), Is.True);
            }
            else
            {
                Assert.That(cultists.IsCultist(victim), Is.True);
                Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + (state == "departed" ? 0 : 200)));
            }

            entities.DeleteEntity(ruleEntity);
            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
