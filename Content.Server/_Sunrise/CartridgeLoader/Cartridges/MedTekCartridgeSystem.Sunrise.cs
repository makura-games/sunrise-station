using Content.Server._Sunrise.Medical.Components;
using Content.Server.Medical.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.Hands.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.CartridgeLoader.Cartridges;

public sealed partial class MedTekCartridgeSystem
{
    /* Расширение системы картриджа MedTek для поддержки химического анализа крови. */

    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;

    private static readonly EntProtoId AdvancedCartridgeProto = "SunriseMedTekCartridgeAdvanced";

    /// <summary>
    /// Проверяет, установлен ли в загрузчике хотя бы один улучшенный картридж MedTek.
    /// </summary>
    /// <param name="loader">Сущность загрузчика (КПК).</param>
    /// <param name="ignoredCartridge">Картридж, который нужно исключить из проверки (например, при его извлечении).</param>
    /// <returns>True, если найден хотя бы один картридж MedTek с улучшением анализа крови.</returns>
    public bool HasUpgradedMedTek(EntityUid loader, EntityUid? ignoredCartridge = null)
    {
        if (!HasComp<CartridgeLoaderComponent>(loader) ||
            !TryComp<ContainerManagerComponent>(loader, out var containerManager))
        {
            return false;
        }

        foreach (var container in containerManager.Containers.Values)
        {
            foreach (var itemUid in container.ContainedEntities)
            {
                if (itemUid == ignoredCartridge)
                    continue;

                if (HasComp<MedTekCartridgeComponent>(itemUid) &&
                    HasComp<BloodstreamCartridgeUpgradeComponent>(itemUid))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Синхронизирует флаг анализа реагентов на компоненте анализатора загрузчика по всем его картриджам.
    /// </summary>
    /// <param name="loader">Сущность загрузчика (КПК).</param>
    /// <param name="analyzer">Опциональный компонент анализатора здоровья на загрузчике.</param>
    /// <param name="ignoredCartridge">Картридж, который нужно исключить из проверки (например, при его извлечении).</param>
    public void SyncMedTekShowReagents(
        EntityUid loader,
        HealthAnalyzerComponent? analyzer = null,
        EntityUid? ignoredCartridge = null)
    {
        if (!Resolve(loader, ref analyzer, false))
            return;

        _healthAnalyzer.SetShowReagents(loader, HasUpgradedMedTek(loader, ignoredCartridge), analyzer);
    }

    /// <summary>
    /// Проверяет, можно ли улучшить картридж MedTek или КПК с картриджем MedTek.
    /// </summary>
    /// <param name="target">Целевая сущность (картридж или КПК).</param>
    /// <param name="found">True, если целевая сущность является картриджем MedTek или содержит его.</param>
    /// <returns>True, если улучшение возможно и ещё не установлено.</returns>
    public bool CanUpgradeMedTek(EntityUid target, out bool found)
    {
        found = false;

        if (HasComp<MedTekCartridgeComponent>(target))
        {
            found = true;
            return !HasComp<BloodstreamCartridgeUpgradeComponent>(target);
        }

        if (!HasComp<CartridgeLoaderComponent>(target) ||
            !TryComp<ContainerManagerComponent>(target, out var containerManager))
        {
            return false;
        }

        foreach (var container in containerManager.Containers.Values)
        {
            foreach (var itemUid in container.ContainedEntities)
            {
                if (!HasComp<MedTekCartridgeComponent>(itemUid))
                    continue;

                found = true;
                if (!HasComp<BloodstreamCartridgeUpgradeComponent>(itemUid))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Выполняет улучшение картриджа MedTek или всех картриджей MedTek внутри КПК.
    /// </summary>
    /// <param name="target">Целевая сущность (картридж или КПК).</param>
    /// <param name="user">Сущность игрока, выполняющего улучшение.</param>
    /// <returns>Суммарная сущность, на которой было применено улучшение (для уведомлений и звука).</returns>
    public EntityUid DoUpgradeMedTek(EntityUid target, EntityUid user)
    {
        // Если кликнули по физическому картриджу в мире/руке — освобождаем руку до спавна
        // и заменяем картридж на продвинутый прототип.
        if (HasComp<MedTekCartridgeComponent>(target) && HasComp<CartridgeComponent>(target))
        {
            var isHeld = _hands.IsHolding(user, target, out var handName);
            var spawnCoords = isHeld
                ? _transform.GetMapCoordinates(user)
                : _transform.GetMapCoordinates(target);

            if (isHeld)
                _hands.TryDrop(user, target, checkActionBlocker: false, doDropInteraction: false);

            Del(target);

            var upgradedCartridge = Spawn(AdvancedCartridgeProto, spawnCoords);
            if (isHeld && handName != null)
                _hands.TryPickup(user, upgradedCartridge, handName, checkActionBlocker: false);

            return upgradedCartridge;
        }

        // Если кликнули по КПК — заменяем вставленные картриджи MedTek на продвинутый прототип прямо в слоте.
        if (!TryComp<ContainerManagerComponent>(target, out var containerManager))
            return target;

        var loaderCoords = _transform.GetMapCoordinates(target);
        var toReplace = new List<(BaseContainer Container, EntityUid OldCartridge)>();

        foreach (var container in containerManager.Containers.Values)
        {
            foreach (var itemUid in container.ContainedEntities)
            {
                if (!HasComp<MedTekCartridgeComponent>(itemUid) ||
                    HasComp<BloodstreamCartridgeUpgradeComponent>(itemUid))
                {
                    continue;
                }

                toReplace.Add((container, itemUid));
            }
        }

        foreach (var (container, oldCartridge) in toReplace)
        {
            _container.Remove(oldCartridge, container, force: true);
            Del(oldCartridge);

            var upgradedCartridge = Spawn(AdvancedCartridgeProto, loaderCoords);
            if (!_container.Insert(upgradedCartridge, container, force: true))
                Del(upgradedCartridge);
        }

        var analyzer = EnsureComp<HealthAnalyzerComponent>(target);
        SyncMedTekShowReagents(target, analyzer);
        return target;
    }
}
