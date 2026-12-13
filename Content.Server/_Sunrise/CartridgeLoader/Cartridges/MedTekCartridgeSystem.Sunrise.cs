using Content.Server._Sunrise.Medical.Components;
using Content.Server.Medical.Components;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Containers;

namespace Content.Server.CartridgeLoader.Cartridges;

/// <summary>
/// Расширение системы картриджа MedTek для поддержки химического анализа крови.
/// </summary>
public sealed partial class MedTekCartridgeSystem
{
    /* Расширение системы картриджа MedTek для поддержки химического анализа крови. */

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
    /// Проверяет, является ли сущность картриджем MedTek, и устанавливает на него улучшение анализа крови.
    /// </summary>
    /// <param name="target">Целевая сущность (картридж или КПК с картриджами).</param>
    /// <param name="found">True, если найден хотя бы один картридж MedTek.</param>
    /// <param name="upgraded">True, если улучшение было успешно установлено хотя бы на один картридж.</param>
    public void TryUpgradeMedTek(EntityUid target, out bool found, out bool upgraded)
    {
        found = false;
        upgraded = false;

        // Если кликнули напрямую по картриджу MedTek
        if (HasComp<MedTekCartridgeComponent>(target))
        {
            found = true;
            if (!HasComp<BloodstreamCartridgeUpgradeComponent>(target))
            {
                EnsureComp<BloodstreamCartridgeUpgradeComponent>(target);
                upgraded = true;
            }

            return;
        }

        // Если кликнули по КПК с установленными картриджами
        if (!HasComp<CartridgeLoaderComponent>(target) ||
            !TryComp<ContainerManagerComponent>(target, out var containerManager))
            return;

        foreach (var container in containerManager.Containers.Values)
        {
            foreach (var itemUid in container.ContainedEntities)
            {
                if (!HasComp<MedTekCartridgeComponent>(itemUid))
                    continue;

                found = true;
                if (HasComp<BloodstreamCartridgeUpgradeComponent>(itemUid))
                    continue;

                EnsureComp<BloodstreamCartridgeUpgradeComponent>(itemUid);
                upgraded = true;
            }
        }

        if (found)
        {
            var analyzer = EnsureComp<HealthAnalyzerComponent>(target);
            SyncMedTekShowReagents(target, analyzer);
        }
    }
}
