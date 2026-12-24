#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Administration.Systems;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Modsuits;

/// <summary>
/// Прогоняет каждый костюм и каждый модуль из прототипов на живом игроке.
/// </summary>
public sealed class ModsuitContentTest : ModsuitTestBase
{
    private const string Core = "SunriseModsuitCoreHigh";
    private const string AnomalyCore = "AnomalyCoreGravity";
    private const int GridRadius = 3;

    /// <summary>
    /// Модули, для применения которых мало одного костюма.
    /// </summary>
    private static readonly HashSet<EntProtoId> ConditionalModules =
    [
        "SunriseModsuitModuleHolster", // Нужно оружие в руке.
        "SunriseModsuitModuleOreBag", // Нужна руда внутри.
    ];

    [SidedDependency(Side.Server)] private readonly ItemSlotsSystem _itemSlots = null!;
    [SidedDependency(Side.Server)] private readonly RejuvenateSystem _rejuvenate = null!;

    public override async Task DoSetup()
    {
        await base.DoSetup();

        // Прыжкам и скачкам нужно место.
        for (var x = -GridRadius; x <= GridRadius; x++)
        {
            for (var y = -GridRadius; y <= GridRadius; y++)
            {
                var coords = new NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + new Vector2(x, y));
                await SetTile(Plating, coords, MapData.Grid);
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void StartingModules_FitTheirSuits()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var (prototype, suit) in GetPrototypes<ModsuitComponent>())
            {
                var modules = suit.StartingModules
                    .Select(id => (Id: id, Comp: GetModule(id)))
                    .ToArray();

                Assert.That(modules.Sum(module => module.Comp.Complexity), Is.LessThanOrEqualTo(suit.MaxComplexity), $"{prototype} is too complex.");
                Assert.That(modules.Select(module => module.Id), Is.Unique, $"{prototype} has duplicated modules.");
                Assert.That(modules.SelectMany(module => module.Comp.Conflicts), Is.Unique, $"{prototype} has conflicting modules.");

                var slots = suit.Parts.SelectMany(part => part.Covers.Append(part.Slot)).ToHashSet();
                Assert.That(modules.SelectMany(module => module.Comp.RequiredParts).Except(slots), Is.Empty, $"{prototype} lacks parts for its modules.");
            }
        }
    }

    [Test]
    public async Task EverySuit_DeploysAndSeals()
    {
        foreach (var (prototype, _) in GetPrototypes<ModsuitComponent>())
        {
            var suit = await EquipSuit(prototype);

            await Server.WaitAssertion(() =>
            {
                if (!Modsuit.TryGetCore(suit, out _))
                    FillSlot(suit, suit.Comp.CoreSlotId, Core);
            });

            await Activate(suit);

            await Server.WaitAssertion(() =>
            {
                Assert.That(Modsuit.GetParts(suit).Count(), Is.EqualTo(suit.Comp.Parts.Count), $"{prototype} lost its parts.");
                Assert.That(Modsuit.GetParts(suit).All(part => part.Comp.Sealed), $"{prototype} did not seal.");

                foreach (var module in Modsuit.GetModules(suit))
                {
                    if (module.Comp.ModuleType == ModsuitModuleType.Passive)
                        Assert.That(module.Comp.Enabled, $"{SToPrettyString(module)} does not work in {prototype}.");
                }
            });

            await ResetPlayer(suit);
        }
    }

    [Test]
    public async Task EveryModule_WorksInSuit()
    {
        // Сбои копятся до конца, чтобы один прогон показал все сломанные модули сразу.
        var failures = new List<string>();

        foreach (var (prototype, _) in GetPrototypes<ModsuitModuleComponent>())
        {
            var suit = await EquipSuit();
            var module = await InsertModule(suit, prototype);

            await Server.WaitAssertion(() =>
            {
                if (STryComp<SocketModsuitModuleComponent>(module, out var socket))
                    FillSlot(module, socket.SlotId, AnomalyCore);
            });

            await Activate(suit);

            if (await CheckModule(suit, module, prototype) is { } failure)
                failures.Add($"{prototype} {failure}");

            await ResetPlayer(suit);
        }

        Assert.That(failures, Is.Empty);
    }

    /// <summary>
    /// Включает и выключает модуль. Возвращает описание сбоя или <see langword="null"/>, если всё работает.
    /// </summary>
    private async Task<string?> CheckModule(Entity<ModsuitComponent> suit, Entity<ModsuitModuleComponent> module, string prototype)
    {
        if (module.Comp.ModuleType == ModsuitModuleType.Passive)
            return module.Comp.Enabled ? null : "does not work in an active suit.";

        if (await UseModule(suit, module) == ConditionalModules.Contains(prototype))
            return "gave an unexpected result when used.";

        if (module.Comp.ModuleType == ModsuitModuleType.Usable)
            return null;

        if (!module.Comp.Enabled)
            return "did not stay enabled.";

        return await UseModule(suit, module) && !module.Comp.Enabled ? null : "can not be disabled.";
    }

    private async Task<bool> UseModule(Entity<ModsuitComponent> suit, Entity<ModsuitModuleComponent> module)
    {
        var used = false;
        await Server.WaitPost(() => used = Modsuit.TryUseModule(suit, module, SPlayer));
        await RunTicks(10);
        return used;
    }

    /// <summary>
    /// Убирает костюм со всем, что выдали модули, и возвращает игрока в исходное состояние.
    /// </summary>
    private async Task ResetPlayer(Entity<ModsuitComponent> suit)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryUnequip(SPlayer, BackSlot, force: true));
            SDeleteNow(suit);

            foreach (var held in HandSys.EnumerateHeld((SPlayer, Hands)).ToArray())
            {
                SDeleteNow(held);
            }

            _rejuvenate.PerformRejuvenate(SPlayer);
            // Координаты игрока отсчитаны от карты, а гравитация есть только у сетки.
            Transform.SetCoordinates(SPlayer, SEntMan.GetCoordinates(PlayerCoords));
            Transform.AttachToGridOrMap(SPlayer);
        });
        await RunTicks(5);
    }

    private void FillSlot(EntityUid owner, string slotId, string prototype)
    {
        var item = SEntMan.SpawnEntity(prototype, SEntMan.GetCoordinates(PlayerCoords));
        Assert.That(_itemSlots.TryInsert(owner, slotId, item, null), $"{prototype} does not fit {SToPrettyString(owner)}.");
    }

    private ModsuitModuleComponent GetModule(EntProtoId id)
    {
        Assert.That(ProtoMan.Index(id).TryGetComponent<ModsuitModuleComponent>(out var module, Factory), $"{id} is not a module.");
        return module!;
    }

    private List<(string Prototype, TComp Comp)> GetPrototypes<TComp>() where TComp : IComponent, new()
    {
        var result = new List<(string, TComp)>();

        foreach (var prototype in ProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (!prototype.Abstract && !Pair.IsTestPrototype(prototype) && prototype.TryGetComponent<TComp>(out var comp, Factory))
                result.Add((prototype.ID, comp));
        }

        return result;
    }
}
