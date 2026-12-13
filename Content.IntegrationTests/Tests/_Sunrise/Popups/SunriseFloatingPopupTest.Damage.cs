#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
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

    [TestCase("Burst")]
    [TestCase("ThreeDamageTypesProduceThreeRows")]
    [TestCase("MixedDamageAndHealingDoNotCancel")]
    [TestCase("ZeroDeltaProducesNoRows")]
    [TestCase("HealingAtMostOneIsHidden")]
    [TestCase("SmallHealingDoesNotHideDamage")]
    [TestCase("HealingIsSummedSeparately")]
    [TestCase("ActualHealingIsClamped")]
    [TestCase("WeaponParentReceivesDamage")]
    [TestCase("NoOriginReceivesNothing")]
    public async Task DamageProducerPreservesAppliedTypes(string scenario)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var network = (IEntityNetworkManager)pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup)
                received.Add(popup);
        }

        EntityUid target = default;
        EntityUid player = default;
        EntityUid weapon = default;
        SunriseFloatingPopupEntry[] expected = [];
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                var entities = pair.Server.EntMan;
                player = entities.SpawnEntity(null, MapCoordinates.Nullspace);
                target = entities.SpawnEntity(null, MapCoordinates.Nullspace);
                pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, player);
                entities.AddComponent<DamageableComponent>(target);
                entities.AddComponent<InjurableComponent>(target);
                var damage = pair.Server.System<DamageableSystem>();
                damage.SetDamage(target,
                    new DamageSpecifier
                    {
                        DamageDict = { ["Heat"] = 10, ["Slash"] = 10 },
                    });
                entities.AddComponent<SunriseDamagePopupComponent>(target);
                var delta = new DamageSpecifier();
                EntityUid? origin = player;
                switch (scenario)
                {
                    case "Burst":
                        delta.DamageDict = new() { ["Blunt"] = 4, ["Heat"] = 2 };
                        expected =
                        [
                            new("SunriseFloatingPopupDamageBlunt", -12, "Blunt"),
                            new("SunriseFloatingPopupDamageHeat", -6, "Heat")
                        ];
                        break;
                    case "ThreeDamageTypesProduceThreeRows":
                        delta.DamageDict = new() { ["Blunt"] = 5, ["Slash"] = 3, ["Heat"] = 2 };
                        expected =
                        [
                            new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
                            new("SunriseFloatingPopupDamageSlash", -3, "Slash"),
                            new("SunriseFloatingPopupDamageHeat", -2, "Heat")
                        ];
                        break;
                    case "MixedDamageAndHealingDoNotCancel":
                        delta.DamageDict = new() { ["Blunt"] = 5, ["Heat"] = -5 };
                        expected =
                        [
                            new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
                            new("SunriseFloatingPopupHealing", 5)
                        ];
                        break;
                    case "ZeroDeltaProducesNoRows":
                        delta.DamageDict["Blunt"] = FixedPoint2.Zero;
                        break;
                    case "HealingAtMostOneIsHidden":
                        delta.DamageDict["Heat"] = -1;
                        break;
                    case "SmallHealingDoesNotHideDamage":
                        delta.DamageDict = new() { ["Blunt"] = 5, ["Heat"] = -1 };
                        expected = [new("SunriseFloatingPopupDamageBlunt", -5, "Blunt")];
                        break;
                    case "HealingIsSummedSeparately":
                        delta.DamageDict = new() { ["Heat"] = -1, ["Slash"] = -1 };
                        expected = [new("SunriseFloatingPopupHealing", 2)];
                        break;
                    case "ActualHealingIsClamped":
                        delta.DamageDict["Heat"] = -100;
                        expected = [new("SunriseFloatingPopupHealing", 10)];
                        break;
                    case "WeaponParentReceivesDamage":
                        weapon = entities.SpawnEntity(null,
                            entities.GetComponent<TransformComponent>(player).Coordinates);
                        pair.Server.System<SharedTransformSystem>().SetParent(weapon, player);
                        origin = weapon;
                        delta.DamageDict["Blunt"] = FixedPoint2.New(2.375);
                        expected = [new("SunriseFloatingPopupDamageBlunt", FixedPoint2.New(-2.375), "Blunt")];
                        break;
                    case "NoOriginReceivesNothing":
                        origin = null;
                        delta.DamageDict["Blunt"] = 5;
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(scenario));
                }

                var damageable = (target, entities.GetComponent<DamageableComponent>(target));
                var before = damage.GetPositiveDamage(damageable);
                damage.TryChangeDamage(target,
                    delta,
                    ignoreResistances: true,
                    origin: origin,
                    ignoreGlobalModifiers: true,
                    ignoreVariance: true);
                var after = damage.GetPositiveDamage(damageable);
                foreach (var (type, amount) in delta.DamageDict)
                {
                    Assert.That(after.DamageDict.GetValueOrDefault(type),
                        Is.EqualTo(
                            FixedPoint2.Max(FixedPoint2.Zero, before.DamageDict.GetValueOrDefault(type) + amount)),
                        $"Фактически применённый урон {type}");
                }
            });
            if (scenario == "Burst")
            {
                for (var hit = 0; hit < 2; hit++)
                {
                    await pair.RunTicksSync(pair.SecondsToTicks(0.08f));
                    if (hit == 0)
                    {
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
                    }
                    await pair.Server.WaitPost(() => pair.Server.System<DamageableSystem>().TryChangeDamage(target,
                        new DamageSpecifier { DamageDict = { ["Blunt"] = 4, ["Heat"] = 2 } },
                        ignoreResistances: true, origin: player, ignoreGlobalModifiers: true, ignoreVariance: true));
                }
            }

            await pair.RunTicksSync(pair.SecondsToTicks(0.65f));
            await pair.Client.WaitAssertion(() =>
            {
                if (scenario == "Burst")
                {
                    Assert.That(received.Count, Is.InRange(2, 3));
                    foreach (var update in received)
                        Assert.That(update.DamageStartTick, Is.EqualTo(received[0].DamageStartTick));
                }
                else
                    Assert.That(received, Has.Count.EqualTo(expected.Length == 0 ? 0 : 1), scenario);
                if (expected.Length == 0)
                    return;
                Assert.That(received[0].Source, Is.EqualTo(pair.Server.EntMan.GetNetEntity(target)));
                Assert.That(received[^1].Entries, Is.EquivalentTo(expected));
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
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var cfg = pair.Client.ResolveDependency<IConfigurationManager>();
        var network = (IEntityNetworkManager)pair.Client.EntMan;
        var received = new List<PopupCoordinatesEvent>();
        var groups = 0;
        EntityUid target = default;
        void OnMessage(object? sender, object message)
        {
            if (message is PopupCoordinatesEvent popup)
                received.Add(popup);
            if (message is SunriseFloatingPopupEvent)
                groups++;
        }

        await pair.Client.WaitPost(() =>
        {
            network.ReceivedSystemMessage += OnMessage;
            cfg.SetCVar(SunriseCCVars.EnhancedPopups, false);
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
                var damage = pair.Server.System<DamageableSystem>();
                void Apply(int blunt, int heat) => damage.TryChangeDamage(target,
                    new DamageSpecifier { DamageDict = { ["Blunt"] = blunt, ["Heat"] = heat } },
                    ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true);

                Apply(5, 3);
                Apply(5, 3);
                Apply(-1, 0);
                Apply(-3, 1);
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(groups, Is.Zero);
                Assert.That(received, Has.Count.EqualTo(3));
                Assert.That(received[0].Message, Is.EqualTo("-8"));
                Assert.That(received[0].Type, Is.EqualTo(PopupType.MediumCautionFloating));
                Assert.That(received[1].Message, Is.EqualTo("-8"));
                Assert.That(received[1].Coordinates, Is.Not.EqualTo(received[0].Coordinates));
                Assert.That(received[2].Message, Is.EqualTo("+2"));
                Assert.That(received[2].Type, Is.EqualTo(PopupType.LargeGreen));
                received.Clear();
                cfg.SetCVar(SunriseCCVars.PopupHealing, false);
                cfg.SetCVar(SunriseCCVars.PopupFractions, false);
            });
            await pair.RunTicksSync(10);
            await pair.Server.WaitPost(() =>
            {
                var damage = pair.Server.System<DamageableSystem>();
                foreach (var amount in new[] { FixedPoint2.New(3.9), FixedPoint2.New(-2) })
                {
                    damage.TryChangeDamage(target,
                        new DamageSpecifier { DamageDict = { ["Blunt"] = amount } },
                        ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true);
                }
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(1));
                Assert.That(received[0].Message, Is.EqualTo("-4"));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                cfg.SetCVar(SunriseCCVars.PopupHealing, true);
                cfg.SetCVar(SunriseCCVars.PopupFractions, SunriseCCVars.PopupFractions.DefaultValue);
                cfg.SetCVar(SunriseCCVars.EnhancedPopups, true);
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
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var cfg = pair.Client.ResolveDependency<IConfigurationManager>();
        var network = (IEntityNetworkManager)pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();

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
                    await pair.Server.WaitPost(() => pair.Server.System<DamageableSystem>()
                        .TryChangeDamage(target,
                            new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } },
                            ignoreResistances: true,
                            origin: structure ? player : null,
                            ignoreGlobalModifiers: true,
                            ignoreVariance: true));
                    await pair.RunTicksSync(pair.SecondsToTicks(0.65f));
                    await pair.Client.WaitAssertion(() => Assert.That(received,
                        Has.Count.EqualTo(shouldShow ? 1 : 0),
                        $"structure={structure}, enabled={enabled}, self={self}, structures={structures}"));
                }
            }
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

            await pair.Server.WaitPost(() =>
            {
                pair.Server.System<DamageableSystem>()
                    .TryChangeDamage(target,
                        new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } },
                        ignoreResistances: true,
                        origin: player,
                        ignoreGlobalModifiers: true,
                        ignoreVariance: true);
            });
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
        var network = (IEntityNetworkManager)pair.Client.EntMan;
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
                server.System<DamageableSystem>()
                    .TryChangeDamage(target,
                        new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } },
                        ignoreResistances: true,
                        origin: attacker,
                        ignoreGlobalModifiers: true,
                        ignoreVariance: true);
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
}
