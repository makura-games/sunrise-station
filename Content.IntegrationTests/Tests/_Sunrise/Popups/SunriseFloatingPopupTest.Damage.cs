#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Sunrise.DamageOverlay;
using Content.Shared._Sunrise.Popups;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupTest
{
    [TestPrototypes]
    private const string DamagePopupPrototypes = """
        - type: entity
          id: SunriseTestDamagePopupStructure
          components:
          - type: Damageable
          - type: Injurable
          - type: SunriseDamagePopup
            isStructure: true
            damagePopupType: SmallFloating
            healPopupType: LargeGreen
            radius: 2
        - type: entity
          id: SunriseTestDestructiblePopupTarget
          components:
          - type: Damageable
          - type: Injurable
          - type: Destructible
            thresholds:
            - trigger:
                !type:DamageTrigger
                damage: 5
              behaviors:
              - !type:DoActsBehavior
                acts: ["Destruction"]
          - type: SunriseDamagePopup
            isStructure: true
        """;

    [Test]
    public async Task DamageBurstUpdatesSameWindowWithoutRestarting()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid player = default;
        EntityUid target = default;
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                (player, target) = SpawnDamagePopupTarget(pair);
                ApplyPopupDamage(pair, target, player, ("Blunt", 4), ("Heat", 2));
            });

            await pair.RunTicksSync(pair.SecondsToTicks(0.08f));
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(1));
                Assert.That(received[0].DamageStartTick, Is.Not.Null);
                Assert.That(received[0].Entries, Is.EquivalentTo(new SunriseFloatingPopupEntry[]
                {
                    new("SunriseFloatingPopupDamageBlunt", -4, "Blunt"),
                    new("SunriseFloatingPopupDamageHeat", -2, "Heat"),
                }));
            });

            for (var hit = 0; hit < 2; hit++)
            {
                await pair.Server.WaitPost(() => ApplyPopupDamage(pair, target, player, ("Blunt", 4), ("Heat", 2)));
                await pair.RunTicksSync(pair.SecondsToTicks(hit == 0 ? 0.08f : 0.65f));
            }

            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received.Count, Is.InRange(2, 3));
                foreach (var update in received)
                    Assert.That(update.DamageStartTick, Is.EqualTo(received[0].DamageStartTick));
                Assert.That(received[0].Source, Is.EqualTo(pair.Server.EntMan.GetNetEntity(target)));
                Assert.That(received[^1].Entries, Is.EquivalentTo(new SunriseFloatingPopupEntry[]
                {
                    new("SunriseFloatingPopupDamageBlunt", -12, "Blunt"),
                    new("SunriseFloatingPopupDamageHeat", -6, "Heat"),
                }));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await pair.Server.WaitPost(() =>
            {
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                pair.Server.EntMan.DeleteEntity(target);
                pair.Server.EntMan.DeleteEntity(player);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public Task ThreeDamageTypesProduceThreeRows() => AssertDamageDeltaPopups(
        [("Blunt", 5), ("Slash", 3), ("Heat", 2)],
        [
            new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
            new("SunriseFloatingPopupDamageSlash", -3, "Slash"),
            new("SunriseFloatingPopupDamageHeat", -2, "Heat"),
        ]);

    [Test]
    public Task MixedDamageAndHealingDoNotCancel() => AssertDamageDeltaPopups(
        [("Blunt", 5), ("Heat", -5)],
        [
            new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
            new("SunriseFloatingPopupHealing", 5),
        ]);

    [Test]
    public Task ZeroDeltaProducesNoRows() => AssertDamageDeltaPopups(
        [("Blunt", FixedPoint2.Zero)],
        []);

    [Test]
    public Task HealingAtMostOneIsHidden() => AssertDamageDeltaPopups(
        [("Heat", -1)],
        []);

    [Test]
    public Task SmallHealingDoesNotHideDamage() => AssertDamageDeltaPopups(
        [("Blunt", 5), ("Heat", -1)],
        [new("SunriseFloatingPopupDamageBlunt", -5, "Blunt")]);

    [Test]
    public Task HealingIsSummedSeparately() => AssertDamageDeltaPopups(
        [("Heat", -1), ("Slash", -1)],
        [new("SunriseFloatingPopupHealing", 2)]);

    [Test]
    public Task ActualHealingIsClamped() => AssertDamageDeltaPopups(
        [("Heat", -100)],
        [new("SunriseFloatingPopupHealing", 10)]);

    [Test]
    public Task WeaponParentReceivesDamage() => AssertDamageDeltaPopups(
        [("Blunt", FixedPoint2.New(2.375))],
        [new("SunriseFloatingPopupDamageBlunt", FixedPoint2.New(-2.375), "Blunt")],
        useChildWeaponOrigin: true);

    [Test]
    public Task NoOriginReceivesNothing() => AssertDamageDeltaPopups(
        [("Blunt", 5)],
        [],
        withoutOrigin: true);

    private async Task AssertDamageDeltaPopups(
        (string Type, FixedPoint2 Amount)[] deltas,
        SunriseFloatingPopupEntry[] expected,
        bool useChildWeaponOrigin = false,
        bool withoutOrigin = false)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid target = default;
        EntityUid player = default;
        EntityUid weapon = default;
        DamageSpecifier before = new();
        DamageSpecifier after = new();
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                var entities = pair.Server.EntMan;
                (player, target) = SpawnDamagePopupTarget(pair);
                EntityUid? origin = player;
                if (useChildWeaponOrigin)
                {
                    weapon = entities.SpawnEntity(null, entities.GetComponent<TransformComponent>(player).Coordinates);
                    pair.Server.System<SharedTransformSystem>().SetParent(weapon, player);
                    origin = weapon;
                }
                else if (withoutOrigin)
                {
                    origin = null;
                }

                var damage = pair.Server.System<DamageableSystem>();
                var damageable = (target, entities.GetComponent<DamageableComponent>(target));
                before = new DamageSpecifier(damage.GetPositiveDamage(damageable));
                ApplyPopupDamage(pair, target, origin, deltas);
                after = new DamageSpecifier(damage.GetPositiveDamage(damageable));
            });

            await pair.RunTicksSync(pair.SecondsToTicks(0.65f));
            await pair.Server.WaitAssertion(() =>
            {
                foreach (var (type, amount) in deltas)
                {
                    Assert.That(after.DamageDict.GetValueOrDefault(type),
                        Is.EqualTo(FixedPoint2.Max(FixedPoint2.Zero, before.DamageDict.GetValueOrDefault(type) + amount)),
                        $"Фактически применённый урон {type}");
                }
            });

            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(expected.Length == 0 ? 0 : 1));
                if (expected.Length == 0)
                    return;

                Assert.That(received[0].Source, Is.EqualTo(pair.Server.EntMan.GetNetEntity(target)));
                Assert.That(received[0].Entries, Is.EquivalentTo(expected));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await pair.Server.WaitPost(() =>
            {
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                if (weapon != default)
                    pair.Server.EntMan.DeleteEntity(weapon);
                pair.Server.EntMan.DeleteEntity(target);
                pair.Server.EntMan.DeleteEntity(player);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OriginalDamageUsesOneCoordinatePopupPerChange()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var cfg = pair.Client.ResolveDependency<IConfigurationManager>();
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        var received = new List<SunriseLegacyDamagePopupEvent>();
        var groups = 0;
        EntityUid target = default;
        var oldEnhanced = cfg.GetCVar(SunriseCCVars.EnhancedDamagePopups);
        var oldHealing = cfg.GetCVar(SunriseCCVars.PopupHealing);
        var oldFractions = cfg.GetCVar(SunriseCCVars.PopupFractions);

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseLegacyDamagePopupEvent popup)
                received.Add(popup);
            if (message is SunriseFloatingPopupEvent)
                groups++;
        }

        await pair.Client.WaitPost(() =>
        {
            network.ReceivedSystemMessage += OnMessage;
            cfg.SetCVar(SunriseCCVars.EnhancedDamagePopups, false);
        });
        try
        {
            await pair.RunTicksSync(10);
            await pair.Server.WaitPost(() =>
            {
                var entities = pair.Server.EntMan;
                target = entities.SpawnEntity(null, MapCoordinates.Nullspace);
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, target);
                entities.AddComponent<DamageableComponent>(target);
                entities.AddComponent<InjurableComponent>(target);
                entities.AddComponent<SunriseDamagePopupComponent>(target);
                ApplyPopupDamage(pair, target, null, ("Blunt", 5), ("Heat", 3));
                ApplyPopupDamage(pair, target, null, ("Blunt", 5), ("Heat", 3));
                ApplyPopupDamage(pair, target, null, ("Blunt", -1), ("Heat", 0));
                ApplyPopupDamage(pair, target, null, ("Blunt", -3), ("Heat", 1));
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(groups, Is.Zero);
                Assert.That(received, Has.Count.EqualTo(3));
                Assert.That(SunriseLegacyDamagePopupEvent.Format(received[0].Amount), Is.EqualTo("-8"));
                Assert.That(received[0].Type, Is.EqualTo(PopupType.MediumCautionFloating));
                Assert.That(SunriseLegacyDamagePopupEvent.Format(received[1].Amount), Is.EqualTo("-8"));
                Assert.That(received[1].Coordinates, Is.Not.EqualTo(received[0].Coordinates));
                Assert.That(SunriseLegacyDamagePopupEvent.Format(received[2].Amount), Is.EqualTo("+2"));
                Assert.That(received[2].Type, Is.EqualTo(PopupType.LargeGreen));
            });

            await pair.Client.WaitPost(() =>
            {
                received.Clear();
                cfg.SetCVar(SunriseCCVars.PopupHealing, false);
                cfg.SetCVar(SunriseCCVars.PopupFractions, false);
            });
            await pair.RunTicksSync(10);
            await pair.Server.WaitPost(() =>
            {
                ApplyPopupDamage(pair, target, null, ("Blunt", FixedPoint2.New(3.9)));
                ApplyPopupDamage(pair, target, null, ("Blunt", FixedPoint2.New(-2)));
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(1));
                Assert.That(SunriseLegacyDamagePopupEvent.Format(received[0].Amount), Is.EqualTo("-4"));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                cfg.SetCVar(SunriseCCVars.PopupHealing, oldHealing);
                cfg.SetCVar(SunriseCCVars.PopupFractions, oldFractions);
                cfg.SetCVar(SunriseCCVars.EnhancedDamagePopups, oldEnhanced);
            });
            await pair.Server.WaitPost(() =>
            {
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                pair.Server.EntMan.DeleteEntity(target);
            });
            await pair.RunTicksSync(10);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DamageOverlaySettingsApplyAfterEveryToggle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var cfg = pair.Client.ResolveDependency<IConfigurationManager>();
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();
        var oldEnable = cfg.GetCVar(SunriseCCVars.DamagePopupsEnable);
        var oldSelf = cfg.GetCVar(SunriseCCVars.DamagePopupsSelf);
        var oldStructures = cfg.GetCVar(SunriseCCVars.DamagePopupsStructures);

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid target = default;
        EntityUid player = default;
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                var entities = pair.Server.EntMan;
                player = entities.SpawnEntity(null, MapCoordinates.Nullspace);
                target = entities.SpawnEntity(null, MapCoordinates.Nullspace);
                entities.AddComponent<DamageableComponent>(target);
                entities.AddComponent<InjurableComponent>(target);
                entities.AddComponent<SunriseDamagePopupComponent>(target);
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, target);
            });
            // Сначала проверяем собственный урон без origin, затем структуру с origin игрока.
            foreach (var structure in new[] { false, true })
            {
                await pair.Server.WaitPost(() =>
                {
                    pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, structure ? player : target);
                    if (structure)
                    {
                        pair.Server.EntMan.DeleteEntity(target);
                        target = pair.Server.EntMan.SpawnEntity("SunriseTestDamagePopupStructure",
                            MapCoordinates.Nullspace);
                    }
                });
                foreach (var (enabled, self, structures, shouldShow) in new[]
                         {
                             (true, true, true, true),
                             (false, true, true, false),
                             (true, true, true, true),
                             (true, false, true, structure),
                             (true, false, false, false),
                             (true, !structure, structure, true),
                             (true, true, true, true),
                         })
                {
                    await pair.Client.WaitPost(() =>
                    {
                        received.Clear();
                        cfg.SetCVar(SunriseCCVars.DamagePopupsEnable, enabled);
                        cfg.SetCVar(SunriseCCVars.DamagePopupsSelf, self);
                        cfg.SetCVar(SunriseCCVars.DamagePopupsStructures, structures);
                    });
                    await pair.RunTicksSync(10);
                    await pair.Server.WaitPost(() =>
                        ApplyPopupDamage(pair, target, structure ? player : null, ("Blunt", 5)));
                    await pair.RunTicksSync(pair.SecondsToTicks(0.65f));
                    await pair.Client.WaitAssertion(() => Assert.That(received,
                        Has.Count.EqualTo(shouldShow ? 1 : 0),
                        $"structure={structure}, enabled={enabled}, self={self}, structures={structures}"));
                }
            }
        }
        finally
        {
            await pair.Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                cfg.SetCVar(SunriseCCVars.DamagePopupsEnable, oldEnable);
                cfg.SetCVar(SunriseCCVars.DamagePopupsSelf, oldSelf);
                cfg.SetCVar(SunriseCCVars.DamagePopupsStructures, oldStructures);
            });
            await pair.Server.WaitPost(() =>
            {
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                pair.Server.EntMan.DeleteEntity(target);
                pair.Server.EntMan.DeleteEntity(player);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestroyedTargetOnHitStillShowsPopupAtLastPosition()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        var clientPopups = pair.Client.System<Content.Client._Sunrise.Popups.SunriseFloatingPopupSystem>();
        EntityUid player = default;
        EntityUid target = default;
        var expectedPos = new MapCoordinates(new Vector2(2, 3), map.MapId);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                var entities = pair.Server.EntMan;
                player = entities.SpawnEntity(null, map.MapCoords);
                target = entities.SpawnEntity("SunriseTestDestructiblePopupTarget", expectedPos);
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, player);
            });
            await pair.RunTicksSync(10);

            await pair.Server.WaitPost(() => ApplyPopupDamage(pair, target, player, ("Blunt", 10)));
            await pair.RunTicksSync(pair.SecondsToTicks(0.65f));

            await pair.Server.WaitAssertion(() => Assert.That(pair.Server.EntMan.Deleted(target), Is.True));
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientPopups.Groups, Has.Count.EqualTo(1));
                var group = clientPopups.Groups[0];
                Assert.That(group.Rows[0].Text, Is.EqualTo("-10"));
                Assert.That(clientPopups.TryGetGroupPosition(group, map.MapId, out var pos), Is.True);
                Assert.That(Vector2.Distance(pos.Position, expectedPos.Position), Is.LessThan(0.01f));
            });

            await pair.Client.WaitPost(() => clientPopups.FrameUpdate(0.5f));
            await pair.Client.WaitAssertion(() => Assert.That(clientPopups.Groups, Has.Count.EqualTo(1)));
        }
        finally
        {
            await pair.Server.WaitPost(() =>
            {
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                if (!pair.Server.EntMan.Deleted(target))
                    pair.Server.EntMan.DeleteEntity(target);
                if (!pair.Server.EntMan.Deleted(player))
                    pair.Server.EntMan.DeleteEntity(player);
                pair.Server.System<SharedMapSystem>().DeleteMap(map.MapId);
            });
        }

        await pair.CleanReturnAsync();
    }

    [TestCase(false, TestName = "SelfDamageProducesOnePopup")]
    [TestCase(true, TestName = "OriginReceivesPopupWhenTargetAlsoHasSession")]
    public async Task DamageRecipientWithPlayerTarget(bool separatePlayers)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Destructive = separatePlayers });
        var server = pair.Server;
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        NetEntity source = default;
        var victim = separatePlayers ? await server.AddDummySession() : pair.Player!;
        EntityUid attacker = default;
        EntityUid target = default;
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await server.WaitPost(() =>
            {
                var entities = server.EntMan;
                target = entities.SpawnEntity(null, MapCoordinates.Nullspace);
                source = entities.GetNetEntity(target);
                entities.AddComponent<DamageableComponent>(target);
                entities.AddComponent<InjurableComponent>(target);
                entities.AddComponent<SunriseDamagePopupComponent>(target);
                attacker = separatePlayers ? entities.SpawnEntity(null, MapCoordinates.Nullspace) : target;
                server.PlayerMan.SetAttachedEntity(victim, target);
                if (separatePlayers)
                    server.PlayerMan.SetAttachedEntity(pair.Player!, attacker);

                ApplyPopupDamage(pair, target, attacker, ("Blunt", 5));
            });
            await pair.RunTicksSync(pair.SecondsToTicks(0.65f));
            await pair.Client.WaitAssertion(() =>
            {
                var messages = received.FindAll(message => message.Source == source);
                Assert.That(messages, Has.Count.EqualTo(1));
                Assert.That(messages[0].Entries, Is.EqualTo(new SunriseFloatingPopupEntry[]
                {
                    new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
                }));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                if (separatePlayers)
                {
                    server.PlayerMan.SetAttachedEntity(victim, null);
                    server.EntMan.DeleteEntity(attacker);
                }

                if (!server.EntMan.Deleted(target))
                    server.EntMan.DeleteEntity(target);
            });
            if (separatePlayers)
                await server.RemoveDummySession(victim);
        }

        await pair.CleanReturnAsync();
    }

    private (EntityUid Player, EntityUid Target) SpawnDamagePopupTarget(TestPair pair)
    {
        var entities = pair.Server.EntMan;
        var player = entities.SpawnEntity(null, MapCoordinates.Nullspace);
        var target = entities.SpawnEntity(null, MapCoordinates.Nullspace);
        pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, player);
        entities.AddComponent<DamageableComponent>(target);
        entities.AddComponent<InjurableComponent>(target);
        pair.Server.System<DamageableSystem>().SetDamage(target,
            new DamageSpecifier
            {
                DamageDict = { ["Heat"] = 10, ["Slash"] = 10 },
            });
        entities.AddComponent<SunriseDamagePopupComponent>(target);
        return (player, target);
    }

    private static void ApplyPopupDamage(
        TestPair pair,
        EntityUid target,
        EntityUid? origin,
        params (string Type, FixedPoint2 Amount)[] deltas)
    {
        var spec = new DamageSpecifier();
        foreach (var (type, amount) in deltas)
        {
            spec.DamageDict[type] = amount;
        }

        pair.Server.System<DamageableSystem>().TryChangeDamage(
            target,
            spec,
            ignoreResistances: true,
            origin: origin,
            ignoreGlobalModifiers: true,
            ignoreVariance: true);
    }
}
